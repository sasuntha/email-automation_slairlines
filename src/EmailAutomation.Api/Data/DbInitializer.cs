using Microsoft.EntityFrameworkCore;
using EmailAutomation.Domain;

namespace EmailAutomation.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(AppDbContext db)
    {
        if (!await db.Categories.AnyAsync())
        {
            db.Categories.AddRange(
                new EmailCategory { Name = "Baggage", Description = "Baggage allowance and excess baggage questions" },
                new EmailCategory { Name = "Excess Baggage", Description = "Purchasing additional baggage" },
                new EmailCategory { Name = "Flight Changes", Description = "Changing travel dates or flights" },
                new EmailCategory { Name = "Refunds", Description = "Refund process and status" },
                new EmailCategory { Name = "Booking Confirmation", Description = "Confirmation delivery and booking lookup" },
                new EmailCategory { Name = "Seat Selection", Description = "Seat selection and seating requests" },
                new EmailCategory { Name = "Special Assistance", Description = "Assistance at the airport and medical requests" },
                new EmailCategory { Name = "Other", Description = "Questions outside approved categories" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.OutlookFolders.AnyAsync())
        {
            db.OutlookFolders.AddRange(
                new OutlookFolder { FolderName = "Automated Responses", Purpose = "Automated" },
                new OutlookFolder { FolderName = "Human Support", Purpose = "HumanSupport" },
                new OutlookFolder { FolderName = "Urgent", Purpose = "Urgent" },
                new OutlookFolder { FolderName = "Ignored", Purpose = "Ignored" },
                new OutlookFolder { FolderName = "Failed", Purpose = "Failed" }
            );
        }

        if (!await db.OutlookFolders.AnyAsync(f => f.Purpose == "HumanInspect"))
            db.OutlookFolders.Add(new OutlookFolder { FolderName = "humaninspect", Purpose = "HumanInspect" });

        if (!await db.EscalationRoutingRules.AnyAsync())
        {
            db.EscalationRoutingRules.AddRange(
                new EscalationRoutingRule { Priority = Priority.Urgent, TeamId = "Duty Team", SortOrder = 1 },
                new EscalationRoutingRule { CategoryId = db.Categories.First(c => c.Name == "Refunds").Id, TeamId = "Refunds", SortOrder = 10 },
                new EscalationRoutingRule { CategoryId = db.Categories.First(c => c.Name == "Special Assistance").Id, TeamId = "Special Assistance", SortOrder = 11 },
                new EscalationRoutingRule { CategoryId = db.Categories.First(c => c.Name == "Flight Changes").Id, TeamId = "Booking Support", SortOrder = 12 },
                new EscalationRoutingRule { TeamId = "Customer Service", SortOrder = 999 }
            );
        }

        if (!await db.AutomationRules.AnyAsync())
        {
            foreach (var category in await db.Categories.ToListAsync())
                db.AutomationRules.Add(new AutomationRule
                {
                    CategoryId = category.Id, LanguageCode = "en", AutoReplyEnabled = false,
                    MinClassificationConfidence = 0.90m, MinMatchScore = 0.80m,
                    Mode = AutomationMode.Shadow, UpdatedBy = "seed"
                });
        }

        var defaults = new Dictionary<string, string>
        {
            ["automation.mode"] = "Shadow",
            ["automation.paused"] = "false",
            ["knowledgebase.version"] = "1",
            ["reference.prefix"] = "SLK",
            ["sla.Urgent.minutes"] = "30",
            ["sla.High.minutes"] = "240",
            ["sla.Normal.minutes"] = "480",
            ["sla.Low.minutes"] = "1440",
            ["reply.daily.limit"] = "3",
            ["reopen.window.days"] = "14",
            ["max.delivery.count"] = "5",
            ["budget.monthly.usd"] = "500",
            ["budget.alert.50"] = "sent",
            ["budget.alert.80"] = "sent"
        };
        foreach (var (key, value) in defaults)
        {
            if (!await db.SystemSettings.AnyAsync(s => s.Key == key))
                db.SystemSettings.Add(new SystemSetting { Key = key, Value = value, UpdatedBy = "seed" });
        }

        if (!await db.FaqQuestions.AnyAsync())
        {
            var baggage = db.Categories.First(c => c.Name == "Baggage");
            var contact = db.Categories.First(c => c.Name == "Other");
            db.FaqQuestions.AddRange(
                new FaqQuestion
                {
                    FaqId = 1, Version = 1, CategoryId = baggage.Id, Intent = "Baggage Allowance",
                    CanonicalQuestion = "What is my baggage allowance?",
                    ApprovedAnswer = "Thank you for contacting SriLankan Airlines. Baggage allowance depends on your route, cabin class and fare type. Please check your booking confirmation or contact our reservations team with your booking reference so we can confirm the exact allowance for your ticket.",
                    LanguageCode = "en", ApprovalStatus = ApprovalStatus.Approved,
                    EffectiveFrom = DateTime.UtcNow, IsActive = true, CreatedBy = "seed",
                    RequiredInformation = "[\"route\",\"cabin\",\"fare type\"]",
                    Examples = { new FaqExample { ExampleText = "how much luggage can I bring", LanguageCode = "en" } }
                },
                new FaqQuestion
                {
                    FaqId = 2, Version = 1, CategoryId = contact.Id, Intent = "Contact Details",
                    CanonicalQuestion = "How can I contact SriLankan Airlines?",
                    ApprovedAnswer = "Thank you for contacting SriLankan Airlines. You can reach our customer relations team through the contact details published on our official website. Please quote your case reference when you write so we can help you faster.",
                    LanguageCode = "en", ApprovalStatus = ApprovalStatus.Approved,
                    EffectiveFrom = DateTime.UtcNow, IsActive = true, CreatedBy = "seed",
                    Examples = { new FaqExample { ExampleText = "what is your phone number", LanguageCode = "en" }, new FaqExample { ExampleText = "how do I contact customer service", LanguageCode = "en" } }
                }
            );
        }

        await db.SaveChangesAsync();
    }
}
