using EmsPortal.Application.Abstractions.Persistence;
using EmsPortal.Application.Common;
using EmsPortal.Application.Abstractions.Security;
using EmsPortal.Application.Email;
using EmsPortal.Application.OptionSets;
using EmsPortal.Domain.Entities;
using EmsPortal.Domain.Enums;
using EmsPortal.Shared.Security;

namespace EmsPortal.Api.Startup;

/// <summary>
/// Seeds a bootstrap Super Admin (and a default tenant) on first startup when the platform has no
/// users, so the system is usable out of the box.
/// </summary>
public static class BootstrapSeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, CancellationToken cancellationToken = default)
    {
        var users = services.GetRequiredService<IUserRepository>();
        var tenants = services.GetRequiredService<ITenantRepository>();
        var hasher = services.GetRequiredService<IPasswordHasher>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var roles = services.GetRequiredService<IRoleRepository>();
        var persons = services.GetRequiredService<IPersonRepository>();

        // System RBAC roles are seeded/refreshed on every startup (independent of users).
        await SeedSystemRolesAsync(roles, unitOfWork, cancellationToken);

        // Platform-default email templates are inserted when missing (never overwriting Super Admin edits).
        await SeedEmailTemplatesAsync(
            services.GetRequiredService<IEmailTemplateRepository>(), unitOfWork, cancellationToken);

        // Platform-standard option lists (e.g. Payment Terms) are inserted when missing.
        await SeedOptionSetsAsync(
            services.GetRequiredService<IOptionSetRepository>(), unitOfWork, cancellationToken);

        // If any user already exists, the platform is initialized.
        if (await users.EmailExistsAsync(GetValue(configuration, "Email", "admin@integrationhub.local"), cancellationToken)
            || (await users.ListAsync(null, null, null, null, null, null, null, null, SortRequest.Default, 1, 1, cancellationToken)).Total > 0)
        {
            return;
        }

        var tenantIdentifier = GetValue(configuration, "TenantIdentifier", "system");
        var tenant = await tenants.GetByIdentifierAsync(tenantIdentifier, cancellationToken);
        if (tenant is null)
        {
            tenant = new Tenant
            {
                Id = Guid.NewGuid(),
                Name = GetValue(configuration, "TenantName", "System"),
                Identifier = tenantIdentifier,
                Status = TenantStatus.Active,
                CreatedDate = DateTime.UtcNow,
            };
            await tenants.AddAsync(tenant, cancellationToken);
        }

        // Seeded just above; required for the bootstrap admin's assignment (RoleId is non-nullable).
        var superAdminRole = await roles.GetByNameAsync(Roles.SuperAdmin, cancellationToken)
            ?? throw new InvalidOperationException("The SuperAdmin system role was not seeded.");

        var password = GetValue(configuration, "Password", "ChangeMe123!");
        var (hash, salt) = hasher.Hash(password);
        var email = GetValue(configuration, "Email", "admin@integrationhub.local");
        var adminId = Guid.NewGuid();

        // The bootstrap admin's personal profile lives on a Person master record (WO-61).
        var person = new Person
        {
            Id = Guid.NewGuid(),
            PersonCode = "PER-" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant(),
            UserId = adminId,
            FirstName = "Bootstrap",
            LastName = "Super Admin",
            DisplayName = "Bootstrap Super Admin",
            PrimaryEmail = email,
            IsActive = true,
        };
        await persons.AddAsync(person, cancellationToken);

        var admin = new User
        {
            Id = adminId,
            Email = email,
            DisplayName = "Bootstrap Super Admin",
            PersonId = person.Id,
            PasswordHash = hash,
            Salt = salt,
            IsActive = true,
            MustChangePassword = false,
            TokenVersion = 1,
            CreatedDate = DateTime.UtcNow,
            TenantRoles =
            {
                new UserTenantRole { Id = Guid.NewGuid(), TenantId = tenant.Id, Role = UserRole.SuperAdmin, RoleId = superAdminRole.Id },
            },
        };
        await users.AddAsync(admin, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedSystemRolesAsync(IRoleRepository roles, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var definitions = new (string Name, string Description, IReadOnlyList<string> Permissions)[]
        {
            (Roles.SuperAdmin, "Full platform access.", Permissions.ForSuperAdmin()),
            (Roles.TenantAdmin, "Manage a tenant's users and configuration.", Permissions.ForTenantAdmin()),
            // Every role below Tenant Admin carries the same COP set, so what a person may do never depends
            // on which of these they hold. The role still decides which pickers offer them.
            (Roles.Partner, "COP Partner: raises, reviews and routes COP requests like every other user.", Permissions.ForCopUser()),
            (Roles.Admin, "COP Admin: sees every COP request on every list, works other people's drafts and returned requests, and runs the COP setup and delegation.", Permissions.ForAdmin()),
            (Roles.Cse, "COP CSE: offerable as the Client Service Executive on an engagement, and as a commission recipient.", Permissions.ForCopUser()),
            (Roles.EngagementExecutive, "COP Engagement Executive: offerable as the Engagement Executive on an engagement.", Permissions.ForCopUser()),
            (Roles.BillingManager, "COP Billing Manager: offerable as the Billing Manager on an engagement.", Permissions.ForCopUser()),
            // Not a seat an engagement names: its holders are on every approver list automatically.
            (Roles.ManagingShareholder, "COP Managing Shareholder: approves every engagement the firm routes, automatically and without being added to it.", Permissions.ForCopUser()),
            (Roles.Shareholder, "COP Shareholder: a shareholder of the firm. Does not approve.", Permissions.ForCopUser()),
        };

        foreach (var (name, description, permissions) in definitions)
        {
            var existing = await roles.GetByNameAsync(name, cancellationToken);
            if (existing is null)
            {
                await roles.AddAsync(new Role
                {
                    Id = Guid.NewGuid(),
                    Name = name,
                    Description = description,
                    IsSystem = true,
                    Permissions = permissions.ToList(),
                }, cancellationToken);
            }
            else
            {
                // Keep the seeded permission set and description authoritative for system roles.
                existing.IsSystem = true;
                existing.Description = description;
                existing.Permissions = permissions.ToList();
                roles.Update(existing);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Seeds the platform-wide default email templates (one per <see cref="EmailTemplateKey"/>).</summary>
    private static async Task SeedEmailTemplatesAsync(IEmailTemplateRepository templates, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var added = false;
        foreach (var def in DefaultEmailTemplates.All)
        {
            if (await templates.GetAsync(null, def.Key, cancellationToken) is not null)
            {
                continue;
            }

            await templates.AddAsync(new EmailTemplate
            {
                Id = Guid.NewGuid(),
                TenantId = null,
                TemplateKey = def.Key,
                Subject = def.Subject,
                Body = def.Body,
            }, cancellationToken);
            added = true;
        }

        if (added)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Seeds the platform-standard option lists (TenantId = null, IsSystem = true).</summary>
    private static async Task SeedOptionSetsAsync(IOptionSetRepository sets, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var created = new List<OptionSet>();
        foreach (var def in DefaultOptionSets.All)
        {
            if (await sets.KeyExistsAsync(null, def.Key, excludeId: null, cancellationToken))
            {
                continue;
            }

            var set = new OptionSet
            {
                Id = Guid.NewGuid(),
                TenantId = null,
                Key = def.Key,
                Name = def.Name,
                ItemSortMode = def.ItemSortMode,
                IsSystem = true,
                IsClosed = def.IsClosed,
                IsActive = true,
                Items = def.Items.Select(i => new OptionSetItem
                {
                    Id = Guid.NewGuid(),
                    TenantId = null,
                    Value = i.Value,
                    Label = i.Label,
                    Description = i.Description,
                    SortOrder = i.SortOrder,
                    IsActive = i.IsActive,
                    MetadataJson = i.MetadataJson,
                    BackgroundColor = i.BackgroundColor,
                    TextColor = i.TextColor,
                    Icon = i.Icon,
                    IsSystem = def.SeedsSystemValues,
                }).ToList(),
            };

            created.Add(set);
        }

        await DefaultOptionSets.LinkDependenciesAsync(sets, null, created, cancellationToken);
        foreach (var set in created)
        {
            await sets.AddSetAsync(set, cancellationToken);
        }

        if (created.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    private static string GetValue(IConfiguration configuration, string key, string fallback)
    {
        var value = configuration[$"Bootstrap:{key}"];
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }
}
