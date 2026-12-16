internal sealed class EngagementError(string code, string message, int status = 409) : Exception(message)
{
    internal string Code { get; } = code;
    internal int Status { get; } = status;
}

internal sealed record EngagementActor(string Id, string Role)
{
    internal static EngagementActor InTeam(string team, string? id, string? required = null)
    {
        EngagementStore.Team(team);
        var role = id switch
        {
            _ when id == team + "-preparer" => "preparer",
            _ when id == team + "-sam" || id == team + "-lee" => "reviewer",
            _ when id == team + "-partner" => "partner",
            _ => null
        };
        if (role == null || required != null && role != required)
            throw new EngagementError("forbidden","Choose a permitted synthetic persona for this team.",403);
        return new(id!,role);
    }
}
