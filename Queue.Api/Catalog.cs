namespace G54.Queue;

public static class Catalog
{
    public static readonly string[] Teller = ["deposit", "withdrawal", "transfer", "account"];
    public static readonly string[] Sales = ["account", "savings", "card", "advice"];
    public static string[] For(string position) => position switch { "TELLER" => Teller, "SALES" => Sales, _ => [] };
    public static bool Allows(string service, string? workType) => service switch
    {
        "deposit" or "withdrawal" or "transfer" => workType == "GIAO_DICH",
        "account" => workType == "MO_TAI_KHOAN",
        "savings" => workType == "HUY_DONG",
        "card" => workType is "THE_TD_CLASSIC" or "THE_TD_GOLD" or "THE_TD_PLATINUM",
        "advice" => workType is null,
        _ => false
    };
}

public sealed record TicketRequest(Guid RequestId, string Identifier, string Service);
public sealed record DeskCommand(Guid RequestId, Guid Employee, string Position, string Action, Guid? VisitId, string? Service, string? WorkType);
public sealed record Feedback(Guid Id, int? Score, string? Comment);
public sealed class QueueError(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
}

