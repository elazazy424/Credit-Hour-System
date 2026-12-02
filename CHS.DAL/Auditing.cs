using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Text.Json;

namespace CHS.DAL
{
    /// <summary>Who is making the current change. Implemented by the API from the signed-in user.</summary>
    public interface ICurrentUserAccessor
    {
        string? UserId { get; }
        string? UserName { get; }
    }

    /// <summary>Scoped holder for the reason of the current change (e.g. a grade correction after publishing).</summary>
    public sealed class AuditContext
    {
        public string? Reason { get; set; }
    }

    /// <summary>
    /// Writes an <see cref="AuditEntry"/> for every insert, update and delete of domain entities,
    /// with the old and new values of each changed property and the user who made the change.
    /// </summary>
    public sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
    {
        private static readonly HashSet<Type> NotAudited = new()
        {
            typeof(AuditEntry), typeof(RequestLog), typeof(Notification), typeof(RefreshToken), typeof(OutboxMessage)
        };

        private readonly ICurrentUserAccessor currentUser;
        private readonly AuditContext auditContext;
        private readonly TimeProvider clock;

        public AuditSaveChangesInterceptor(ICurrentUserAccessor currentUser, AuditContext auditContext, TimeProvider clock)
        {
            this.currentUser = currentUser;
            this.auditContext = auditContext;
            this.clock = clock;
        }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            AddAuditEntries(eventData.Context);
            return base.SavingChanges(eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            AddAuditEntries(eventData.Context);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        private void AddAuditEntries(DbContext? context)
        {
            if (context == null)
                return;

            var now = clock.GetUtcNow();
            var entries = context.ChangeTracker.Entries()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                .Where(e => e.Entity.GetType().Namespace == typeof(Student).Namespace && !NotAudited.Contains(e.Entity.GetType()))
                .ToList();

            foreach (var entry in entries)
            {
                var changes = new Dictionary<string, object?>();
                foreach (var property in entry.Properties)
                {
                    if (property.Metadata.IsConcurrencyToken)
                        continue;

                    switch (entry.State)
                    {
                        case EntityState.Added:
                            changes[property.Metadata.Name] = new { New = property.CurrentValue };
                            break;
                        case EntityState.Deleted:
                            changes[property.Metadata.Name] = new { Old = property.OriginalValue };
                            break;
                        case EntityState.Modified when property.IsModified && !Equals(property.OriginalValue, property.CurrentValue):
                            changes[property.Metadata.Name] = new { Old = property.OriginalValue, New = property.CurrentValue };
                            break;
                    }
                }

                if (entry.State == EntityState.Modified && changes.Count == 0)
                    continue;

                context.Set<AuditEntry>().Add(new AuditEntry
                {
                    EntityName = entry.Metadata.ClrType.Name,
                    EntityKey = KeyOf(entry),
                    Action = entry.State.ToString(),
                    Changes = JsonSerializer.Serialize(changes),
                    UserId = currentUser.UserId,
                    UserName = currentUser.UserName,
                    Reason = auditContext.Reason,
                    Timestamp = now
                });
            }
        }

        private static string KeyOf(EntityEntry entry)
        {
            var key = entry.Metadata.FindPrimaryKey();
            if (key == null)
                return string.Empty;

            // Generated keys are temporary until saved; the audit row then shows "new".
            return string.Join(",", key.Properties.Select(p =>
            {
                var prop = entry.Property(p.Name);
                return prop.IsTemporary ? "new" : Convert.ToString(prop.CurrentValue, System.Globalization.CultureInfo.InvariantCulture);
            }));
        }
    }
}
