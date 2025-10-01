// File: Services/NotificationOutboxProcessor.cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PRPO.Infrastructure.Data; // <-- ganti sesuai lokasi AppDbContext Anda
using System.Security.Claims;


namespace PRPO.Services // <-- ganti sesuai struktur namespace project Anda
{
    public class NotificationOutboxProcessor : BackgroundService
    {
        private readonly IServiceProvider _sp;
        private readonly IHubContext<NotificationHub> _hub;
        private readonly ILogger<NotificationOutboxProcessor> _logger;

        // konfigurasi ringan
        private const int BatchSize = 200;
        private static readonly TimeSpan IdleDelay = TimeSpan.FromMilliseconds(250);
        private const int MaxAttempt = 5;

        public NotificationOutboxProcessor(
            IServiceProvider sp,
            IHubContext<NotificationHub> hub,
            ILogger<NotificationOutboxProcessor> logger)
        {
            _sp = sp;
            _hub = hub;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("NotificationOutboxProcessor started.");
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var processedAny = await ProcessBatchAsync(stoppingToken);
                    if (!processedAny)
                    {
                        await Task.Delay(IdleDelay, stoppingToken);
                    }
                }
                catch (OperationCanceledException)
                {
                    // shutting down
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Unhandled error in NotificationOutboxProcessor loop.");
                    // small backoff to avoid tight error loop
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                }
            }
            _logger.LogInformation("NotificationOutboxProcessor stopped.");
        }

        private async Task<bool> ProcessBatchAsync(CancellationToken ct)
        {
            await using var scope = _sp.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // 1) Ambil batch Outbox status NEW (0)
            var outboxes = await db.NotificationOutboxes
                .Where(x => x.Status == 0)
                .OrderBy(x => x.CreatedAtUtc)
                .Take(BatchSize)
                .ToListAsync(ct);

            if (outboxes.Count == 0)
                return false;

            // 2) Tandai Processing (1) + Attempt++
            foreach (var ob in outboxes)
            {
                ob.Status = 1; // Processing
                ob.Attempt += 1;
            }
            await db.SaveChangesAsync(ct);

            var notifications = new List<Notification>(outboxes.Count);
            var perUserPayloads = new Dictionary<string, List<object>>();

            // 3) Proses tiap Outbox
            foreach (var ob in outboxes)
            {
                try
                {
                    var payload = JsonSerializer.Deserialize<NotificationPayload>(ob.Payload);
                    if (payload is null || string.IsNullOrWhiteSpace(payload.UserId))
                        throw new InvalidOperationException("Invalid payload or missing UserId.");

                    var notif = new Notification
                    {
                        Id = Guid.NewGuid(),
                        UserId = payload.UserId,
                        Title = payload.Title,
                        Message = payload.Message,
                        Url = payload.Url,
                        Severity = payload.Severity,
                        CreatedAtUtc = DateTime.UtcNow,
                        IsRead = false,
                    };
                    notifications.Add(notif);

                    if (!perUserPayloads.TryGetValue(payload.UserId, out var list))
                        perUserPayloads[payload.UserId] = list = new List<object>();

                    // payload ringan untuk client
                    list.Add(new
                    {
                        id = notif.Id,
                        title = notif.Title,
                        message = notif.Message,
                        url = notif.Url,
                        severity = notif.Severity,
                        createdAtUtc = notif.CreatedAtUtc
                    });

                    // sukses
                    ob.Status = 2; // Done
                    ob.ProcessedAtUtc = DateTime.UtcNow;
                    ob.LastError = null;
                }
                catch (Exception exItem)
                {
                    // retry bila Attempt <= MaxAttempt
                    if (ob.Attempt >= MaxAttempt)
                    {
                        ob.Status = 3; // Failed permanen
                        ob.LastError = Truncate(exItem.Message, 1000);
                        _logger.LogWarning("Outbox {OutboxId} failed permanently after {Attempt} attempts: {Error}",
                            ob.Id, ob.Attempt, ob.LastError);
                    }
                    else
                    {
                        ob.Status = 0; // back to New for retry next loop
                        ob.LastError = Truncate(exItem.Message, 1000);
                        _logger.LogWarning("Outbox {OutboxId} will retry (Attempt={Attempt}): {Error}",
                            ob.Id, ob.Attempt, ob.LastError);
                    }
                }
            }

            // 4) Insert notifications batch (sekali jalan)
            if (notifications.Count > 0)
            {
                db.Notifications.AddRange(notifications);
            }

            await db.SaveChangesAsync(ct);

            // 5) Broadcast per user group (user:{UserId})
            foreach (var kv in perUserPayloads)
            {
                try
                {
                    await _hub.Clients
                        .Group(NotificationHub.GroupName(kv.Key))
                        .SendAsync("Notify", kv.Value, cancellationToken: ct);
                }
                catch (Exception exPush)
                {
                    // Push gagal tidak membatalkan DB (notif sudah tersimpan). Client akan ambil via polling/next event.
                    _logger.LogError(exPush, "Failed to push SignalR notifications for user {UserId}", kv.Key);
                }
            }

            return true;
        }

        private static string Truncate(string? s, int max)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Length <= max ? s : s.Substring(0, max);
        }
    }
}
