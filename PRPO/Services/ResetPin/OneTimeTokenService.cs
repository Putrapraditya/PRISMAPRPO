using System;
using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace PRPO.Web.Services
{
    public class OneTimeTokenService : IOneTimeTokenService
    {
        private class Entry
        {
            public string UserId { get; init; } = "";
            public DateTimeOffset Expiry { get; init; }
        }

        // ringan & cepat; jika mau terdistribusi pakai IDistributedCache
        private static readonly ConcurrentDictionary<string, Entry> _store = new();

        public string Issue(string userId, TimeSpan ttl)
        {
            // token acak 32-byte → Base64Url (tanpa '+' '/' '=')
            var bytes = RandomNumberGenerator.GetBytes(32);
            var token = Convert.ToBase64String(bytes)
                               .Replace("+", "-").Replace("/", "_").TrimEnd('=');

            var entry = new Entry { UserId = userId, Expiry = DateTimeOffset.UtcNow.Add(ttl) };
            _store[token] = entry;
            return token;
        }

        public bool Validate(string token, out string? userId)
        {
            userId = null;
            if (string.IsNullOrWhiteSpace(token)) return false;

            if (!_store.TryGetValue(token, out var entry)) return false;

            if (entry.Expiry <= DateTimeOffset.UtcNow)
            {
                _store.TryRemove(token, out _);
                return false;
            }

            userId = entry.UserId;
            return true;
        }

        public void Revoke(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return;
            _store.TryRemove(token, out _);
        }
    }
}
