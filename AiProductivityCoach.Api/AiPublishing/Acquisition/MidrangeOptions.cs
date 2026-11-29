namespace AiProductivityCoach.Api.AiPublishing.Acquisition
{
    /// <summary>Connection details for the MIDRANGE WordPress site (config section "Midrange"), kept out of source control.</summary>
    public sealed class MidrangeOptions
    {
        public const string HttpClientName = "midrange";

        public string SiteUrl { get; set; } = string.Empty;
        public string BasicAuthUsername { get; set; } = string.Empty;
        public string BasicAuthPassword { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;

        /// <summary>
        /// Switches the MIDRANGE preview page on (config "Midrange:PreviewEnabled"). It stays off until the preview page
        /// exists on the MIDRANGE site, so nobody is ever sent to an address that is not there yet.
        /// </summary>
        public bool PreviewEnabled { get; set; }

        public bool PreviewReady => PreviewEnabled && IsConfigured;

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(SiteUrl) &&
            !string.IsNullOrWhiteSpace(BasicAuthUsername) &&
            !string.IsNullOrWhiteSpace(ApiKey);
    }
}
