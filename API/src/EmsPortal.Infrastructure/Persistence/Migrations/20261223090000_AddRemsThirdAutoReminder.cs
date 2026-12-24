using System;
using EmsPortal.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmsPortal.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The third automatic COP form reminder (day 7), and THF's wording for the day 3 and day 5 ones put on the
    /// stored platform defaults, since the seeder never rewrites a template. A tenant's own override is left alone.
    /// </summary>
    [DbContext(typeof(EmsPortalDbContext))]
    [Migration("20261223090000_AddRemsThirdAutoReminder")]
    public partial class AddRemsThirdAutoReminder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ThirdAutoReminderHandledOnUtc", table: "REMS", type: "datetime2", nullable: true);

            migrationBuilder.Sql("""
                UPDATE EmailTemplates
                SET Subject = N'A Quick Reminder | Your THF Client Set-up',
                    Body = N'<p>Hello {{ClientName}},</p>
                <p>We''re looking forward to working with you! As a reminder, your THF Client Set-Up Form is still awaiting completion.</p>
                <p>The form takes just 5&ndash;10 minutes and provides the information we need to establish your account.</p>
                <p>Please complete it within five business days of your original invitation.</p>
                <p><a href="{{FormLink}}" style="display:inline-block;padding:10px 20px;background-color:#1f4e79;color:#ffffff;text-decoration:none;font-weight:bold;border-radius:4px;">COMPLETE CLIENT SET-UP FORM</a></p>
                <p>If you have any questions or need assistance, please contact your THF representative.</p>
                <p>Thank you!</p>',
                    UpdatedOnUtc = SYSUTCDATETIME()
                WHERE TemplateKey = N'RemsFormFirstAutoReminder' AND TenantId IS NULL;

                UPDATE EmailTemplates
                SET Subject = N'Action Requested | Complete Your THF Client Set-up',
                    Body = N'<p>Hello {{ClientName}},</p>
                <p>We''re following up because we have not yet received your completed THF Client Set-Up Form.</p>
                <p>Completing this step allows our team to finalize your client profile and prepare for the services we''ll be providing. Please take a few minutes to complete your form today.</p>
                <p><a href="{{FormLink}}" style="display:inline-block;padding:10px 20px;background-color:#1f4e79;color:#ffffff;text-decoration:none;font-weight:bold;border-radius:4px;">COMPLETE CLIENT SET-UP FORM</a></p>
                <p>The process takes approximately 5&ndash;10 minutes.</p>
                <p>If you have questions or are having difficulty completing the form, please contact your THF representative so we can assist.</p>
                <p>Thank you for your attention to this important step.</p>',
                    UpdatedOnUtc = SYSUTCDATETIME()
                WHERE TemplateKey = N'RemsFormSecondAutoReminder' AND TenantId IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "ThirdAutoReminderHandledOnUtc", table: "REMS");
        }
    }
}
