#!/usr/bin/env bash
set -uo pipefail
export PATH="/home/z/.dotnet:$PATH"
cd /home/z/my-project
rm -f /tmp/smk.db
rm -rf /tmp/render && mkdir -p /tmp/render
export ASPNETCORE_URLS=http://127.0.0.1:5099 Database__Provider=Sqlite
export ConnectionStrings__Default="Data Source=/tmp/smk.db" Ai__Provider=Rules Auth__Mode=Dev
dotnet src/EmailAutomation.Api/bin/Debug/net8.0/EmailAutomation.Api.dll > /tmp/api.log 2>&1 &
API=$!
node scripts/static_proxy.js > /tmp/proxy.log 2>&1 &
NG=$!
trap 'kill $API $NG 2>/dev/null || true; agent-browser close >/dev/null 2>&1 || true' EXIT

for i in $(seq 1 40); do curl -sf -m 2 http://127.0.0.1:5099/api/health > /dev/null && break; sleep 1; done
curl -sf -m 2 http://127.0.0.1:4200 > /dev/null || { echo "PROXY FAILED"; exit 1; }

A='-H X-Dev-Role:Administrator -H X-Dev-User:admin@slk.lk'
curl -s $A -H 'Content-Type: application/json' -X POST http://127.0.0.1:5099/api/admin/automation/mode -d '{"mode":"Automatic"}' > /dev/null
curl -s -H 'Content-Type: application/json' -X POST http://127.0.0.1:5099/api/dev/inbound \
  -d '{"sender":"pasenger@example.com","subject":"Baggage allowance question","body":"Dear Sir or Madam, what is the checked baggage allowance for my flight from Colombo to London on booking reference ABC123 in economy class? Kind regards, John","recipients":"ccperson@example.com"}' > /dev/null
sleep 5
curl -s $A -H 'Content-Type: application/json' -X PUT http://127.0.0.1:5099/api/settings/reply.htmlTemplate \
  -d '{"value":"<div style=\"border-top:4px solid #0d3b66\">{{body}}<p>SriLankan Airlines · Ref {{reference}}</p></div>"}' > /dev/null

agent-browser open http://127.0.0.1:4200 >/dev/null 2>&1
sleep 3
agent-browser snapshot -i >/dev/null 2>&1
ADMIN_REF=$(agent-browser snapshot -i -c 2>/dev/null | rg -o 'ref=e\d+' -N | head -20 >/dev/null; echo ok)
# find refs dynamically
SIGNIN=$(agent-browser snapshot -i -c 2>/dev/null | rg 'Sign in"' | rg -o 'ref=e\d+' | head -1 | cut -d= -f2)
EMAIL=$(agent-browser snapshot -i -c 2>/dev/null | rg 'EMAIL ADDRESS' | rg -o 'ref=e\d+' | head -1 | cut -d= -f2)
ADMIN=$(agent-browser snapshot -i -c 2>/dev/null | rg 'Administrator' | rg -o 'ref=e\d+' | head -1 | cut -d= -f2)
echo "refs: admin=$ADMIN email=$EMAIL signin=$SIGNIN"
agent-browser click "@$ADMIN" >/dev/null 2>&1
agent-browser fill "@$EMAIL" 'admin@slk.lk' >/dev/null 2>&1
agent-browser click "@$SIGNIN" >/dev/null 2>&1
sleep 3
echo "after login: $(agent-browser get url 2>/dev/null | tail -1)"
agent-browser screenshot /tmp/render/01_dashboard.png >/dev/null 2>&1

agent-browser open http://127.0.0.1:4200/cases >/dev/null 2>&1
sleep 3
echo "cases url: $(agent-browser get url 2>/dev/null | tail -1)"
FIRSTROW=$(agent-browser snapshot -i -c 2>/dev/null | rg 'SLK-2026' | rg -o 'ref=e\d+' | head -1 | cut -d= -f2)
echo "first case row ref: $FIRSTROW"
agent-browser click "@$FIRSTROW" >/dev/null 2>&1
sleep 3
echo "case url: $(agent-browser get url 2>/dev/null | tail -1)"
agent-browser screenshot /tmp/render/02_case_overview.png >/dev/null 2>&1
NOTESTAB=$(agent-browser snapshot -i -c 2>/dev/null | rg 'Notes' | rg -o 'ref=e\d+' | head -1 | cut -d= -f2)
echo "notes tab ref: $NOTESTAB"
agent-browser click "@$NOTESTAB" >/dev/null 2>&1
sleep 2
echo "=== Outlook-only case notes ==="
NOTES_SNAPSHOT=$(agent-browser snapshot 2>/dev/null)
echo "$NOTES_SNAPSHOT" | rg -i "Reply history \(read only\)|Internal notes" | head -4
if echo "$NOTES_SNAPSHOT" | rg -q "Send reply"; then
  echo "Portal reply action is still visible"
  exit 1
fi
agent-browser screenshot /tmp/render/03_case_notes.png >/dev/null 2>&1

agent-browser open http://127.0.0.1:4200/operations >/dev/null 2>&1
sleep 3
echo "=== operations cards ==="
agent-browser snapshot 2>/dev/null | rg -i "Reply email template|reply.htmlTemplate|body.placeholder|Save template" | head -6
agent-browser screenshot /tmp/render/04_operations.png >/dev/null 2>&1

agent-browser close >/dev/null 2>&1 || true
echo done
