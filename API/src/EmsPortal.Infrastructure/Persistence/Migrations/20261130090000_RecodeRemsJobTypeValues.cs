using EmsPortal.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmsPortal.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Data only. The values of REMS.JobType become THF's own abbreviations (their sheet, 30 Nov 2026), in
    /// the platform list and every tenant's copy. Requests hold a job type by item id, so none is touched.
    /// Labels and values a firm added itself are left alone.
    /// </summary>
    [DbContext(typeof(EmsPortalDbContext))]
    [Migration("20261130090000_RecodeRemsJobTypeValues")]
    public partial class RecodeRemsJobTypeValues : Migration
    {
        // Old value, label, new value. Kept in step with DefaultOptionSets.
        private const string Map = """
            DECLARE @map TABLE ([OldValue] nvarchar(200) NOT NULL, [Label] nvarchar(400) NOT NULL, [NewValue] nvarchar(200) NOT NULL);
            INSERT INTO @map ([OldValue], [Label], [NewValue]) VALUES
                (N'agreed_upon_procedures', N'Agreed Upon Procedures', N'AUP'),
                (N'audit', N'Audit', N'AUDIT'),
                (N'examination', N'Examination', N'EXAM'),
                (N'compilation', N'Compilation', N'COMP'),
                (N'review', N'Review', N'REVIEW'),
                (N'soc', N'SOC', N'SOC'),
                (N'ebp_audit', N'EBP Audit', N'EBP-AUDIT'),
                (N'1040', N'1040 - Individual', N'1040'),
                (N'1041_estate', N'1041 - Estate', N'1041-E'),
                (N'1120_pc', N'1120-PC - Property & Casualty Insurance', N'1120-PC'),
                (N'990', N'990 - Tax-Exempt', N'990'),
                (N'1065', N'1065 - Partnership', N'1065'),
                (N'1041_trust', N'1041 - Trust', N'1041-T'),
                (N'1120', N'1120 - C Corporation', N'1120-C'),
                (N'1120_s', N'1120-S - S Corporation', N'1120-S'),
                (N'tax_other', N'Tax Other', N'TAX-OTHER'),
                (N'706', N'706 - Estate', N'706'),
                (N'709', N'709 - Gift', N'709'),
                (N'8752', N'8752 - Tax', N'8752'),
                (N'plan_administration_and_5500', N'EBP Administration and 5500', N'EBP-ADMIN'),
                (N'estate_planning', N'Estate Planning', N'ESTATE PLAN'),
                (N'consulting', N'Consulting', N'CONSULT'),
                (N'governmental_consulting_services', N'Governmental Consulting Services', N'GCS'),
                (N'client_accounting_services', N'Client Accounting Services', N'CAS'),
                (N'litigation_support', N'Litigation Support', N'LITIGATION'),
                (N'forensic_accounting', N'Forensic Accounting', N'FORENSIC'),
                (N'business_valuation', N'Business Valuation', N'BUSINES VAL'),
                (N'it_services', N'IT Services', N'IT SVCS'),
                (N'mergers_acquisitions', N'Mergers & Acquisitions', N'M&A'),
                (N'peer_review', N'Peer Review', N'PEER'),
                (N'nonchargeable_administrative', N'Nonchargeable - Administrative', N'ADMIN'),
                (N'nonchargeable_internal_firm_accounting', N'NONCHARGEABLE - INTERNAL FIRM ACCOUNTING', N'FIRM'),
                (N'nonchargeable_leave_time', N'Nonchargeable - Leave Time', N'LEAVE'),
                (N'nonchargeable_personnel', N'Nonchargeable - Personnel', N'PERSONNEL'),
                (N'nonchargeable_internal_it', N'NONCHARGEABLE - INTERNAL IT', N'IT'),
                (N'nonchargeable_recruiting', N'Nonchargeable - Recruiting', N'RECRUITING'),
                (N'nonchargeable_education', N'Nonchargeable - Education', N'EDUCATION'),
                (N'nonchargeable_professional', N'Nonchargeable - Professional', N'PROFESSIONAL'),
                (N'nonchargeable_marketing', N'Nonchargeable - Marketing', N'MARKETING'),
                (N'nonchargeable_chamber_of_commerce_conference', N'Nonchargeable - Chamber of Commerce Conference', N'CHAMBER CONF'),
                (N'nonchargeable_client_social', N'Nonchargeable - Client Social', N'CLIENT SOCIAL'),
                (N'nonchargeable_finrep', N'Nonchargeable - FINREP', N'FINREP'),
                (N'nonchargeable_firm_forum', N'Nonchargeable - Firm Forum', N'FIRM FORUM'),
                (N'nonchargeable_synergy', N'Nonchargeable - Synergy', N'SYNERGY'),
                (N'nonchargeable_shareholder_meetings', N'Nonchargeable - Shareholder Meetings', N'SHAREHOLDERS'),
                (N'nonchargeable_holiday_party', N'Nonchargeable - Holiday Party', N'HOLIDAY PARTY');

            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // An item is found by its old value or by its label, one per new value in a list, and skipped
            // where an item of the firm's own already holds that value (the unique index would refuse it).
            migrationBuilder.Sql(Map + """
                WITH hit AS (
                    SELECT i.[Id], m.[NewValue],
                           ROW_NUMBER() OVER (
                               PARTITION BY i.[OptionSetId], m.[NewValue]
                               ORDER BY CASE WHEN i.[Value] = m.[NewValue] THEN 0 WHEN i.[Value] = m.[OldValue] THEN 1 ELSE 2 END,
                                        i.[CreatedOnUtc], i.[Id]) AS rn
                    FROM [OptionSetItems] i
                    JOIN [OptionSets] s ON s.[Id] = i.[OptionSetId]
                    JOIN @map m ON i.[Value] = m.[OldValue] OR LTRIM(RTRIM(i.[Label])) = m.[Label]
                    WHERE s.[Key] = N'REMS.JobType' AND i.[Deleted] = 0
                )
                UPDATE i SET i.[Value] = h.[NewValue], i.[UpdatedOnUtc] = SYSUTCDATETIME()
                FROM [OptionSetItems] i
                JOIN hit h ON h.[Id] = i.[Id] AND h.rn = 1
                WHERE i.[Value] <> h.[NewValue] COLLATE Latin1_General_BIN2
                  AND NOT EXISTS (
                      SELECT 1 FROM [OptionSetItems] x
                      WHERE x.[OptionSetId] = i.[OptionSetId] AND x.[Deleted] = 0 AND x.[Id] <> i.[Id]
                        AND x.[Value] = h.[NewValue]
                        AND x.[Id] NOT IN (SELECT [Id] FROM hit WHERE rn = 1));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Map + """
                UPDATE i SET i.[Value] = m.[OldValue], i.[UpdatedOnUtc] = SYSUTCDATETIME()
                FROM [OptionSetItems] i
                JOIN [OptionSets] s ON s.[Id] = i.[OptionSetId]
                JOIN @map m ON i.[Value] = m.[NewValue]
                WHERE s.[Key] = N'REMS.JobType' AND i.[Deleted] = 0
                  AND i.[Value] <> m.[OldValue] COLLATE Latin1_General_BIN2
                  AND NOT EXISTS (
                      SELECT 1 FROM [OptionSetItems] x
                      WHERE x.[OptionSetId] = i.[OptionSetId] AND x.[Deleted] = 0 AND x.[Id] <> i.[Id]
                        AND x.[Value] = m.[OldValue]);
                """);
        }
    }
}
