using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace CHS.BLL.Services
{
    public static class OutboxTypes
    {
        /// <summary>An email to send. Payload: <see cref="EmailMessage"/>.</summary>
        public const string Email = "email.send";

        public const string EnrollmentChanged = "enrollment.changed";
        public const string GradesPublished = "grades.published";
        public const string GradeCorrected = "grade.corrected";
        public const string HoldChanged = "hold.changed";
        public const string StudentChanged = "student.changed";
    }

    public sealed record EmailMessage(string To, string Subject, string Body);

    /// <summary>
    /// Adds integration events and emails to the outbox table. They are saved with the caller's
    /// SaveChanges (same transaction) and delivered later by a background worker.
    /// </summary>
    public interface IOutbox
    {
        void Add(string type, object payload);
    }

    public sealed class Outbox : IOutbox
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        private readonly AppDbContext db;
        private readonly TimeProvider clock;

        public Outbox(AppDbContext db, TimeProvider clock)
        {
            this.db = db;
            this.clock = clock;
        }

        public void Add(string type, object payload)
        {
            db.OutboxMessages.Add(new OutboxMessage
            {
                Type = type,
                Payload = JsonSerializer.Serialize(payload, Json),
                OccurredAt = clock.GetUtcNow()
            });
        }
    }

    public interface INotificationService
    {
        /// <summary>Adds an in-app notification for the student's account (if any) and queues an email. Saved with the caller's SaveChanges.</summary>
        Task NotifyStudentAsync(int studentId, string title, string body, CancellationToken ct = default);

        Task NotifyInstructorAsync(int instructorId, string title, string body, CancellationToken ct = default);

        Task<IReadOnlyList<CHS.BLL.Dtos.NotificationDto>> GetForUserAsync(string userId, bool unreadOnly, CancellationToken ct = default);

        Task<bool> MarkReadAsync(string userId, long notificationId, CancellationToken ct = default);
    }

    public sealed class NotificationService : INotificationService
    {
        private readonly AppDbContext db;
        private readonly IOutbox outbox;
        private readonly TimeProvider clock;

        public NotificationService(AppDbContext db, IOutbox outbox, TimeProvider clock)
        {
            this.db = db;
            this.outbox = outbox;
            this.clock = clock;
        }

        public async Task NotifyStudentAsync(int studentId, string title, string body, CancellationToken ct = default)
        {
            var target = await db.Students.Where(s => s.Id == studentId)
                .Select(s => new { s.Email, UserId = s.User != null ? s.User.Id : null })
                .FirstOrDefaultAsync(ct);
            if (target == null)
                return;

            Notify(target.UserId, target.Email, title, body);
        }

        public async Task NotifyInstructorAsync(int instructorId, string title, string body, CancellationToken ct = default)
        {
            var target = await db.Instructors.Where(i => i.Id == instructorId)
                .Select(i => new { i.Email, UserId = i.User != null ? i.User.Id : null })
                .FirstOrDefaultAsync(ct);
            if (target == null)
                return;

            Notify(target.UserId, target.Email, title, body);
        }

        private void Notify(string? userId, string email, string title, string body)
        {
            if (userId != null)
            {
                db.Notifications.Add(new Notification
                {
                    UserId = userId,
                    Title = title,
                    Body = body,
                    CreatedAt = clock.GetUtcNow()
                });
            }

            if (!string.IsNullOrWhiteSpace(email))
                outbox.Add(OutboxTypes.Email, new EmailMessage(email, title, body));
        }

        public async Task<IReadOnlyList<CHS.BLL.Dtos.NotificationDto>> GetForUserAsync(string userId, bool unreadOnly, CancellationToken ct = default)
        {
            var query = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
            if (unreadOnly)
                query = query.Where(n => n.ReadAt == null);

            return await query.OrderByDescending(n => n.CreatedAt).Take(100)
                .Select(n => new CHS.BLL.Dtos.NotificationDto(n.Id, n.Title, n.Body, n.CreatedAt, n.ReadAt))
                .ToListAsync(ct);
        }

        public async Task<bool> MarkReadAsync(string userId, long notificationId, CancellationToken ct = default)
        {
            var notification = await db.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, ct);
            if (notification == null)
                return false;

            notification.ReadAt ??= clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return true;
        }
    }
}
