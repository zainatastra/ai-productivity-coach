using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AiProductivityCoach.Api.AiPublishing.Domain;

namespace AiProductivityCoach.Api.AiPublishing.Preview
{
    public sealed record PreviewClaims(string ProviderId, string Uid, string Platform, long ExpiresAt, long Epoch);

    /// <summary>
    /// The secret link to a company's preview page. The link carries who it is for (provider, person, platform), when it
    /// expires and a "version" number, all signed with a server-only key, so nothing has to be stored and a link can be
    /// made again at any time. It only opens while that person still has access (checked by the caller) and while its
    /// version matches: raising the version cancels every link already handed out.
    /// </summary>
    public static class PreviewToken
    {
        public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

        /// <summary>A key made from a secret the server already holds, so no new setting is needed.</summary>
        public static byte[] DeriveKey(string secret) =>
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes("midrange-preview-v1"));

        private static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[]? FromB64(string text)
        {
            try
            {
                var padded = text.Replace('-', '+').Replace('_', '/');
                padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
                return Convert.FromBase64String(padded);
            }
            catch (FormatException)
            {
                return null;
            }
        }

        private sealed record Payload(string p, string u, string pl, long e, long v);

        public static string Create(byte[] key, PreviewClaims claims)
        {
            var payload = B64(JsonSerializer.SerializeToUtf8Bytes(new Payload(claims.ProviderId, claims.Uid, claims.Platform, claims.ExpiresAt, claims.Epoch)));
            var signature = B64(HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(payload)));

            return $"{payload}.{signature}";
        }

        /// <summary>The claims of a valid, unexpired, untampered token; otherwise null (and nothing says why).</summary>
        public static PreviewClaims? Read(byte[] key, string? token, DateTimeOffset now)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Length > 600) return null;

            var parts = token.Split('.');
            if (parts.Length != 2) return null;

            var given = FromB64(parts[1]);
            if (given == null) return null;

            var expected = HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(parts[0]));
            if (!CryptographicOperations.FixedTimeEquals(expected, given)) return null;

            var json = FromB64(parts[0]);
            if (json == null) return null;

            Payload? payload;
            try
            {
                payload = JsonSerializer.Deserialize<Payload>(json);
            }
            catch (JsonException)
            {
                return null;
            }

            if (payload == null || string.IsNullOrWhiteSpace(payload.p) || string.IsNullOrWhiteSpace(payload.u)) return null;
            if (!Platforms.IsValid(payload.pl)) return null;
            if (payload.e <= now.ToUnixTimeSeconds()) return null;

            return new PreviewClaims(payload.p, payload.u, payload.pl, payload.e, payload.v);
        }
    }
}
