internal sealed record CompletionEvidence(bool Ready, Guid? EventId, int? Revision, string Reason);

internal sealed class BillingCompletion(DispatchStore dispatch, DispatcherClient partner)
{
    internal async Task<CompletionEvidence> Read(WorkOrder order, string dispatchReference)
    {
        var visit = (await dispatch.Bookings()).SingleOrDefault(row => row.Reference == dispatchReference);
        if (visit is not { Booking: "Confirmed", State: "Linked", JobId: long id } || visit.Depot != order.Depot)
            return Held("Verified dispatch link required");
        try
        {
            var latest = (await partner.Field<FieldSnapshot>($"field/{id}")).Event;
            if (latest == null) return Held("Missing completion record");
            var history = await partner.Field<FieldEvent[]>($"field/{id}/history?until={latest.Revision}");
            return Verify(dispatchReference, order.Depot, id, history, latest);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return Held("Completion evidence unavailable");
        }
    }

    internal static CompletionEvidence Verify(string reference, string depot, long jobId,
        IReadOnlyList<FieldEvent> history, FieldEvent latest)
    {
        if (history.Count != 4 || latest != history[^1] ||
            history.Select(e => e.Id).Distinct().Count() != history.Count)
            return Held("Missing completion, history gap or conflicting revision");

        var technician = history[0].Technician;
        for (var index = 0; index < history.Count; index++)
        {
            var row = history[index];
            var validCode = index switch
            {
                0 => row.Code == "SET",
                1 => row.Code is "GO" or "TRAVEL",
                2 => row.Code == "SITE",
                _ => row.Code == "DONE"
            };
            if (!validCode || row.Revision != index + 1 || row.Reference != reference ||
                row.JobId != jobId || row.Depot != depot || row.Id == Guid.Empty || row.Technician != technician)
                return Held("Missing completion, history gap or conflicting revision");
        }

        return new(true, latest.Id, latest.Revision, "Completed with contiguous history");
    }

    private static CompletionEvidence Held(string reason) => new(false, null, null, reason);
}
