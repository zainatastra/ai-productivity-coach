using Google.Cloud.Firestore;

namespace AiProductivityCoach.Api.AiPublishing.Acquisition
{
    /// <summary>
    /// The frozen copy of a company (profile, about page and all pieces) that the public EY ERIC pages read.
    /// Used by the admin's "approve" decision and by "Send to EY ERIC" (which publishes an unclaimed, admin-created profile live).
    /// </summary>
    public static class ApprovedSnapshot
    {
        public static async Task<Dictionary<string, object>> BuildAsync(DocumentSnapshot companyDoc)
        {
            var data = companyDoc.ToDictionary();

            string Str(string key) => data.TryGetValue(key, out var v) ? v?.ToString() ?? string.Empty : string.Empty;
            List<string> Strings(string key) => data.TryGetValue(key, out var v) && v is IEnumerable<object> items
                ? items.Select(x => x?.ToString() ?? string.Empty).ToList()
                : new List<string>();

            var company = new Dictionary<string, object>
            {
                { "id", companyDoc.Id },
                { "name", Str("name") },
                { "slug", Str("slug") },
                { "shortDescription", Str("shortDescription") },
                { "websiteUrl", Str("websiteUrl") },
                { "email", Str("email") },
                { "phone", Str("phone") },
                { "address", Str("address") },
                { "categories", Strings("categories") },
                { "logoUrl", Str("logoUrl") },
                { "bannerUrl", Str("bannerUrl") }
            };

            var aboutDoc = await companyDoc.Reference.Collection("about").Document("profile").GetSnapshotAsync();

            return new Dictionary<string, object>
            {
                { "company", company },
                { "about", aboutDoc.Exists ? Safe(aboutDoc) : new Dictionary<string, object>() },
                { "posts", await ReadAsync(companyDoc.Reference, "posts") },
                { "whitepapers", await ReadAsync(companyDoc.Reference, "whitepapers") },
                { "products", await ReadAsync(companyDoc.Reference, "products") },
                { "contacts", await ReadAsync(companyDoc.Reference, "contacts") },
                { "appointments", await ReadAsync(companyDoc.Reference, "appointments") },
                { "webinars", await ReadAsync(companyDoc.Reference, "webinars") },
                { "events", await ReadAsync(companyDoc.Reference, "events") }
            };
        }

        private static async Task<List<object>> ReadAsync(DocumentReference companyRef, string collectionName)
        {
            var snapshot = await companyRef.Collection(collectionName).GetSnapshotAsync();
            return snapshot.Documents.Select(doc => (object)Safe(doc)).ToList();
        }

        private static Dictionary<string, object> Safe(DocumentSnapshot doc)
        {
            var result = new Dictionary<string, object> { { "id", doc.Id } };

            foreach (var pair in doc.ToDictionary())
            {
                if (pair.Key is "createdBy" or "ownerUid" || pair.Key.EndsWith("ObjectPath", StringComparison.Ordinal))
                    continue;

                result[pair.Key] = pair.Value;
            }

            return result;
        }
    }
}
