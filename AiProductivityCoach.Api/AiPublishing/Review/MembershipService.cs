using Google.Cloud.Firestore;
using AiProductivityCoach.Api.AiPublishing.Domain;
using AiProductivityCoach.Api.AiPublishing.Services;

namespace AiProductivityCoach.Api.AiPublishing.Review
{
    /// <summary>
    /// Which company login may see which provider: ai_provider_members/{providerId}_{uid}.
    /// This is the ONLY source of company access; nothing a client sends can widen it.
    /// </summary>
    public sealed class MembershipService
    {
        private readonly FirestoreDb _firestore;

        public MembershipService(FirestoreDb firestore)
        {
            _firestore = firestore;
        }

        private CollectionReference Members => _firestore.Collection(AiCollections.Members);

        public static string IdOf(string providerId, string uid) => $"{providerId}_{uid}";

        /// <summary>
        /// Gives a person access to a provider on a platform. One entry per person and provider carries all of the
        /// platforms they hold, so a second invitation adds a platform instead of replacing the first. An entry that
        /// was removed starts again with just this platform.
        /// </summary>
        public async Task AddAsync(string providerId, string uid, string email, string platform, string invitationId)
        {
            var docRef = Members.Document(IdOf(providerId, uid));

            await _firestore.RunTransactionAsync(async tx =>
            {
                var snap = await tx.GetSnapshotAsync(docRef);
                var existing = snap.Exists ? snap.ToDictionary() : new Dictionary<string, object>();
                var active = snap.Exists && FirestoreApi.GetString(existing, "status") == "active";

                var platforms = PlatformScope.Merge(active ? PlatformScope.MemberPlatforms(existing) : Enumerable.Empty<string>(), platform);

                // Preview links carry this number. A brand-new entry gets a new one, so links from before an earlier
                // removal can never come back to life when the same person is added again.
                var previewEpoch = active ? FirestoreApi.GetLong(existing, "previewEpoch", 0) : DateTimeOffset.UtcNow.ToUnixTimeSeconds();

                tx.Set(docRef, new Dictionary<string, object>
                {
                    ["providerId"] = providerId,
                    ["uid"] = uid,
                    ["email"] = email,
                    // "platform" is kept for older readers: the first of the platforms.
                    ["platform"] = platforms.FirstOrDefault() ?? platform,
                    ["platforms"] = platforms,
                    ["invitationId"] = invitationId,
                    ["previewEpoch"] = previewEpoch,
                    ["status"] = "active",
                    ["createdAt"] = active && existing.TryGetValue("createdAt", out var created) && created != null
                        ? created
                        : Timestamp.GetCurrentTimestamp()
                });
            });
        }

        /// <summary>Whether the person is an active member of the provider, and which platforms they hold there.</summary>
        public async Task<(bool IsMember, List<string> Platforms)> PlatformsOfAsync(string providerId, string uid)
        {
            if (string.IsNullOrWhiteSpace(providerId) || string.IsNullOrWhiteSpace(uid)) return (false, new List<string>());

            var snap = await Members.Document(IdOf(providerId, uid)).GetSnapshotAsync();
            if (!snap.Exists || FirestoreApi.GetString(snap.ToDictionary(), "status") != "active") return (false, new List<string>());

            return (true, PlatformScope.MemberPlatforms(snap.ToDictionary()));
        }

        /// <summary>The platforms a person (by email) already holds, in any provider.</summary>
        public async Task<List<string>> PlatformsHeldByEmailAsync(string email)
        {
            var snapshot = await Members.WhereEqualTo("email", email).Limit(20).GetSnapshotAsync();

            return snapshot.Documents
                .Select(doc => doc.ToDictionary())
                .Where(data => FirestoreApi.GetString(data, "status") == "active")
                .SelectMany(PlatformScope.MemberPlatforms)
                .Distinct()
                .ToList();
        }

        /// <summary>The platforms a person (by account) already holds, in any provider.</summary>
        public async Task<List<string>> PlatformsHeldAsync(string uid) =>
            (await MembershipsOfAsync(uid)).SelectMany(m => m.Platforms).Distinct().ToList();

        /// <summary>Every provider the person is an active member of, with the platforms they hold there.</summary>
        public async Task<List<(string ProviderId, List<string> Platforms)>> MembershipsOfAsync(string uid)
        {
            var snapshot = await Members.WhereEqualTo("uid", uid).Limit(20).GetSnapshotAsync();

            return snapshot.Documents
                .Select(doc => doc.ToDictionary())
                .Where(data => FirestoreApi.GetString(data, "status") == "active" && FirestoreApi.GetString(data, "providerId").Length > 0)
                .Select(data => (FirestoreApi.GetString(data, "providerId"), PlatformScope.MemberPlatforms(data)))
                .ToList();
        }

        public async Task<bool> IsMemberAsync(string providerId, string uid)
        {
            if (string.IsNullOrWhiteSpace(providerId) || string.IsNullOrWhiteSpace(uid)) return false;

            var snap = await Members.Document(IdOf(providerId, uid)).GetSnapshotAsync();
            return snap.Exists && FirestoreApi.GetString(snap.ToDictionary(), "status") == "active";
        }

        public async Task<List<string>> ProviderIdsOfAsync(string uid)
        {
            var snapshot = await Members.WhereEqualTo("uid", uid).Limit(20).GetSnapshotAsync();

            return snapshot.Documents
                .Where(doc => FirestoreApi.GetString(doc.ToDictionary(), "status") == "active")
                .Select(doc => FirestoreApi.GetString(doc.ToDictionary(), "providerId"))
                .Where(id => id.Length > 0)
                .Distinct()
                .ToList();
        }

        public async Task<List<Dictionary<string, object?>>> ListAsync(string providerId)
        {
            var snapshot = await Members.WhereEqualTo("providerId", providerId).Limit(50).GetSnapshotAsync();

            return snapshot.Documents
                .Where(doc => FirestoreApi.GetString(doc.ToDictionary(), "status") == "active")
                .Select(doc =>
                {
                    var row = FirestoreApi.ToApi(doc);
                    row["platforms"] = PlatformScope.MemberPlatforms(doc.ToDictionary());
                    return row;
                })
                .ToList();
        }

        public async Task<bool> RemoveAsync(string providerId, string uid)
        {
            var docRef = Members.Document(IdOf(providerId, uid));
            var snap = await docRef.GetSnapshotAsync();
            if (!snap.Exists) return false;

            await docRef.DeleteAsync();
            return true;
        }
    }
}
