#!/usr/bin/env bash
set -euo pipefail
export PATH="/home/z/.dotnet:$PATH"
cd /home/z/my-project
rm -f /tmp/smk.db
export ASPNETCORE_URLS=http://127.0.0.1:5099 Database__Provider=Sqlite
export ConnectionStrings__Default="Data Source=/tmp/smk.db" Ai__Provider=Rules Auth__Mode=Dev
dotnet src/EmailAutomation.Api/bin/Debug/net8.0/EmailAutomation.Api.dll > /tmp/api.log 2>&1 &
API=$!
trap 'kill $API 2>/dev/null || true' EXIT

for i in $(seq 1 30); do
  curl -sf -m 2 http://127.0.0.1:5099/api/health > /dev/null && break
  sleep 1
done
echo "== health ==" && curl -s http://127.0.0.1:5099/api/health | head -c 200; echo

A='-H X-Dev-Role:Administrator -H X-Dev-User:admin@slk.lk'

echo "== switch to Automatic mode =="
curl -s $A -H 'Content-Type: application/json' -X POST http://127.0.0.1:5099/api/admin/automation/mode -d '{"mode":"Automatic"}' -w ' [%{http_code}]'; echo

echo "== ingest email (sender + one Cc) =="
curl -s -H 'Content-Type: application/json' -X POST http://127.0.0.1:5099/api/dev/inbound \
  -d '{"sender":"pasenger@example.com","subject":"Baggage allowance question","body":"Dear Sir or Madam, what is the checked baggage allowance for my flight from Colombo to London on booking reference ABC123 in economy class? Kind regards, John 4111111111111111","recipients":"ccperson@example.com"}' \
  -w ' [%{http_code}]'; echo
sleep 5

echo "== case state =="
curl -s $A 'http://127.0.0.1:5099/api/cases?page=1&pageSize=5' > /tmp/cases.json
python3 - <<'PY'
import json
d = json.load(open('/tmp/cases.json'))
for c in d['Items']:
    print('case', c['Id'], c['ReferenceNo'], c['Status'])
PY
CASE_REF=$(python3 -c "import json;print(json.load(open('/tmp/cases.json'))['Items'][0]['ReferenceNo'])")
curl -s $A "http://127.0.0.1:5099/api/cases/$CASE_REF" > /tmp/case.json
VERSION=$(python3 -c "import json;print(json.load(open('/tmp/case.json'))['Version'])")
CASE_ID=$(python3 -c "import json;print(json.load(open('/tmp/case.json'))['Id'])")

echo "== reply with Cc + Bcc (agent, cc not yet authorised - must 403) =="
curl -s -H 'X-Dev-Role:Agent' -H 'X-Dev-User:agent@slk.lk' -H 'Content-Type: application/json' \
  -H "If-Match: $VERSION" -H 'Idempotency-Key: smoke-cc-bcc-1' \
  -X POST "http://127.0.0.1:5099/api/cases/$CASE_ID/reply" \
  -d '{"bodyText":"Here is your answer.","cc":"ccperson@example.com","bcc":"team@slk.lk"}' \
  -w ' [%{http_code}]'; echo

echo "== authorise the copied participant =="
PART_ID=$(python3 - <<PY
import json
d = json.load(open('/tmp/case.json'))
print(next(p['Id'] for p in d['Participants'] if p['EmailAddress'] == 'ccperson@example.com'))
PY
)
curl -s $A -H 'Content-Type: application/json' -X POST "http://127.0.0.1:5099/api/cases/$CASE_ID/participants/$PART_ID/authorise" \
  -d '{"reason":"Verified travel agent by phone"}' -w ' [%{http_code}]'; echo

echo "== reply with Cc + Bcc again (must 202) =="
curl -s -H 'X-Dev-Role:Agent' -H 'X-Dev-User:agent@slk.lk' -H 'Content-Type: application/json' \
  -H "If-Match: $VERSION" -H 'Idempotency-Key: smoke-cc-bcc-1b' \
  -X POST "http://127.0.0.1:5099/api/cases/$CASE_ID/reply" \
  -d '{"bodyText":"Here is your answer.","cc":"ccperson@example.com","bcc":"pasenger@example.com"}' \
  -w ' [%{http_code}]'; echo

echo "== reply with unauthorised Cc (must 403) =="
curl -s -H 'X-Dev-Role:Agent' -H 'X-Dev-User:agent@slk.lk' -H 'Content-Type: application/json' \
  -H "If-Match: $VERSION" -H 'Idempotency-Key: smoke-cc-bcc-2' \
  -X POST "http://127.0.0.1:5099/api/cases/$CASE_ID/reply" \
  -d '{"bodyText":"Should fail.","cc":"stranger@example.com"}' \
  -w ' [%{http_code}]'; echo

echo "== reply with supervisor override (must 202 + audit) =="
curl -s -H 'X-Dev-Role:Supervisor' -H 'X-Dev-User:sup@slk.lk' -H 'Content-Type: application/json' \
  -H "If-Match: $VERSION" -H 'Idempotency-Key: smoke-cc-bcc-3' \
  -X POST "http://127.0.0.1:5099/api/cases/$CASE_ID/reply" \
  -d '{"bodyText":"Override test.","to":"external@example.com","overrideReason":"Customer requested external party"}' \
  -w ' [%{http_code}]'; echo

echo "== stored recipients on replies (sqlite) =="
python3 - <<'PY'
import sqlite3, json
con = sqlite3.connect('/tmp/smk.db')
for rid, rec, status in con.execute("SELECT Id, Recipients, SendStatus FROM OutgoingReplies ORDER BY Id"):
    print(f'reply {rid} [{status}] recipients = {rec!r}')
PY

echo "== set corporate template setting =="
curl -s $A -H 'Content-Type: application/json' -X PUT http://127.0.0.1:5099/api/settings/reply.htmlTemplate \
  -d '{"value":"<div style=\"border-top:4px solid #0d3b66;font-family:Segoe UI,Arial,sans-serif\">{{body}}<p style=\"color:#888;font-size:12px\">SriLankan Airlines · Ref {{reference}}</p></div>"}' \
  -w ' [%{http_code}]'; echo
curl -s $A http://127.0.0.1:5099/api/settings | python3 -c "import json,sys; print([s for s in json.load(sys.stdin)['items'] if s['Key']=='reply.htmlTemplate'])"

echo "== case participants (Cc recorded) =="
python3 - <<'PY'
import sqlite3
con = sqlite3.connect('/tmp/smk.db')
for r in con.execute("SELECT EmailAddress, Role, AuthorisationStatus FROM CaseParticipants"):
    print(r)
PY
