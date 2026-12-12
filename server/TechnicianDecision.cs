using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record AssignmentOrder(Guid Id, Proposal Review);
internal sealed record AssignmentReceipt(AssignmentOrder Order, string Outcome, FieldEvent Evidence);

internal static partial class TechnicianLog
{
    private static async Task<AssignmentReceipt?> Receipt(NpgsqlConnection db, NpgsqlTransaction tx, Guid id)
    {
        var value = await ScalarAsync(db,tx,default,"SELECT result FROM technician_receipt WHERE operation_id=$1", id);
        return value is string json ? JsonSerializer.Deserialize<AssignmentReceipt>(json,DispatchStore.Json) : null;
    }

    private static async Task<IResult> Decide(AssignmentOrder order, NpgsqlDataSource source, HttpContext context)
    {
        var requested = order.Review;
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await ScalarAsync(db,tx,default,"SELECT id FROM partner_job WHERE id=$1 FOR UPDATE",requested.JobId);
        if (await Receipt(db,tx,order.Id) is { } existing)
            return existing.Order == order ? Results.Ok(existing) : Results.Conflict();
        var current = await Latest(db,tx,requested.JobId);
        if (current == null || requested.Depot != "South" || current.Depot != requested.Depot ||
            current.Reference != requested.Reference) return Results.Conflict();
        var allowed = current.Revision == requested.Revision && current.Id == requested.EventId &&
            current.Technician == requested.Original && current.Code == "SET" && requested.Proposed != current.Technician;
        if (allowed)
        {
            await ExecuteAsync(db,tx,default,"""
                INSERT INTO technician_history(job_id,revision,technician,code,operation_id)
                VALUES ($1,$2,$3,'SET',$4)
                """, current.JobId,current.Revision+1,requested.Proposed,order.Id);
            current = (await Latest(db,tx,current.JobId))!;
        }
        var receipt = new AssignmentReceipt(order,allowed ? "Applied" : "Refused",current);
        await ExecuteAsync(db,tx,default,"INSERT INTO technician_receipt(operation_id,result) VALUES ($1,$2::jsonb)",
            order.Id,JsonSerializer.Serialize(receipt,DispatchStore.Json));
        await tx.CommitAsync();
        return Results.Ok(receipt);
    }
}
