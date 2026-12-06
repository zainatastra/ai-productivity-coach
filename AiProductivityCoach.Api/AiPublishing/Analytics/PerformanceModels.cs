namespace AiProductivityCoach.Api.AiPublishing.Analytics
{
    /// <summary>One published piece of a company (the type is article, whitepaper or webinar).</summary>
    public sealed record PieceInfo(string Id, string Type, string Title);

    /// <summary>One lead: a whitepaper download form or a webinar sign-up.</summary>
    public sealed record LeadEvent(string PieceId, string Type, DateTime At);

    public sealed record BookingEvent(DateTime At, long PriceCents);

    public sealed record Kpi(long Value, long Previous, double? ChangePercent);

    public sealed record SeriesPoint(string Day, long Views, long Leads);

    public sealed record PieceRow(string Id, string Type, string Title, long Views, long Leads, double ConversionPercent);

    public sealed record TypeRow(string Type, int Pieces, long Views, long Leads, double ConversionPercent);

    /// <summary>Everything the dashboard, the PDF and the email show for one company and period.</summary>
    public sealed record PerformanceReport(
        string ProviderId,
        string ProviderName,
        string From,
        string To,
        int Days,
        bool ViewsTracked,
        bool Published,
        Kpi Views,
        Kpi ProfileViews,
        Kpi Downloads,
        Kpi Leads,
        Kpi Bookings,
        IReadOnlyList<SeriesPoint> Series,
        IReadOnlyList<PieceRow> TopPieces,
        IReadOnlyList<TypeRow> ByType,
        IReadOnlyList<string> Tips,
        string Summary);
}
