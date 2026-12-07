using System.Text;
using System.Text.Json;

namespace AiProductivityCoach.Api.AiPublishing.Media
{
    /// <summary>What the researched profile says about a company, as the input for its banner.</summary>
    public sealed record BannerBrief(
        string Name, string Headline, string ShortDescription, string Overview,
        IReadOnlyList<string> Specialties, IReadOnlyList<string> Categories,
        IReadOnlyList<string> Topics, IReadOnlyList<string> Industries, IReadOnlyList<string> Products,
        string Digest = "");

    /// <summary>
    /// Lets the AI think up the banner picture from what the company actually does, instead of picking one of a few
    /// stock scenes by keyword. Only builds the question and reads the answer; the call itself is made by
    /// <see cref="ProfileMediaService"/> so this stays testable without a network.
    /// </summary>
    public static class BannerSceneWriter
    {
        public const string System =
            "You are an art director who designs website banner pictures for B2B company profiles. " +
            "You get facts about ONE company and describe ONE picture for its banner, in English, as a concrete scene. " +
            "Rules: " +
            "(1) The picture must make a viewer understand what THIS company does and for whom: show the real objects, " +
            "places, machines, materials or workflows of its actual business and industry (for example servers and racks " +
            "for IBM i hosting, a warehouse with pallets for logistics software, a production line for ERP for manufacturers, " +
            "a trading floor of screens for finance software). " +
            "(2) Never fall back to a generic picture: avoid vague 'abstract glowing network lines', 'geometric shapes' or " +
            "'modern workspace' unless the facts really say that is the business. Two different companies must get clearly different scenes. " +
            "(3) Use only what the facts support; do not invent products, customers or places. " +
            "(4) No text, letters, numbers, logos, brand names or recognizable real people (small anonymous silhouettes from far away are fine). " +
            "(5) Wide panoramic composition: keep the subject in the horizontal middle band. " +
            "(6) Name a colour mood and a lighting style that fit the industry, and pick a photographic or illustrative style " +
            "that suits this company (for example architectural photography, macro photography, isometric 3D render, flat editorial illustration). " +
            "(7) Read ALL the facts, including the content the company publishes, and find the ONE most distinctive thing it does or " +
            "believes in; build the picture around that (for example a company writing about database-independent software: " +
            "interchangeable database cylinders plugging into one stable application block). " +
            "(8) Do not use these clichés unless the facts are literally about them: an office desk with laptop, coffee cup or plant, " +
            "a city skyline, handshakes, light bulbs, abstract glowing lines. " +
            "Answer only with JSON: {\"scene\": \"2-3 sentences describing the picture\"}.";

        public static string BuildUser(BannerBrief brief)
        {
            var text = new StringBuilder();

            void Line(string label, string? value)
            {
                if (!string.IsNullOrWhiteSpace(value)) text.Append(label).Append(": ").AppendLine(Clip(value.Trim(), 700));
            }

            void List(string label, IReadOnlyList<string> values)
            {
                if (values.Count > 0) text.Append(label).Append(": ").AppendLine(Clip(string.Join("; ", values.Take(10)), 500));
            }

            Line("Company", brief.Name);
            Line("Claim", brief.Headline);
            Line("Short description", brief.ShortDescription);
            Line("About", brief.Overview);
            List("Products", brief.Products);
            List("Specialties", brief.Specialties);
            List("Topics", brief.Topics);
            List("Target industries", brief.Industries);
            List("Categories", brief.Categories);

            if (!string.IsNullOrWhiteSpace(brief.Digest))
                text.AppendLine("Content the company publishes and what the engine learned about it:").AppendLine(Clip(brief.Digest.Trim(), 4500));

            return "Facts about the company:\n" + text + "\nDescribe the banner picture.";
        }

        /// <summary>The scene from the model's JSON answer, or null when it is missing, too short or unusable.</summary>
        public static string? ParseScene(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;

            try
            {
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("scene", out var node) || node.ValueKind != JsonValueKind.String) return null;

                var scene = string.Join(' ', (node.GetString() ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                return scene.Length is >= 30 and <= 900 ? scene : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];
    }
}
