using Npgsql;
using static BookingStore;

internal sealed record Progress(string Code);
internal sealed record FieldEvent(Guid Id, long JobId, string Reference, string Depot, int Revision,
    string Technician, string Code, Guid? Operation);

internal static partial class TechnicianLog
{
    internal static void Map(RouteGroupBuilder partner)
    {
        partner.MapGet("/field/contract", () => new FieldContract("field-1"));
        partner.MapGet("/field/shift", Shift);
        partner.MapPost("/field/change", Decide);
        partner.MapGet("/field/receipt/{id:guid}", ReadReceipt);
        partner.MapGet("/field/{id:long}", Snapshot);
        partner.MapGet("/field/{id:long}/history", History);
        partner.MapPost("/field/{id:long}", Move);
    }

    internal static Task Assign(NpgsqlConnection db, NpgsqlTransaction tx, long id, string reference) =>
        ExecuteAsync(db, tx, default, """
            INSERT INTO technician_history(job_id,revision,technician,code) VALUES ($1,1,$2,'SET')
            """, id, reference switch { "RG-S-202" => "Ari", "RG-S-203" => "Bea", _ => "Cam" });

    private static async Task<List<FieldEvent>> History(long id, NpgsqlDataSource source,
        int after = 0, int until = int.MaxValue, int take = 8)
    {
        await using var db = await source.OpenConnectionAsync();
        return await ReadAsync(db, null, default, """
            SELECT h.id, h.job_id, j.payload->>'booking', j.payload->>'depot', h.revision,
                   h.technician, h.code, h.operation_id
            FROM technician_history h JOIN partner_job j ON h.job_id=j.id
            WHERE job_id=$1 AND revision>$2 AND revision<=$3 ORDER BY revision LIMIT $4
            """, Parse, id, after, until, Math.Clamp(take, 1, 8));
    }

    private static FieldEvent Parse(NpgsqlDataReader row) => new(row.GetGuid(0),row.GetInt64(1),row.GetString(2),
        row.GetString(3),row.GetInt32(4),row.GetString(5),row.GetString(6),row.IsDBNull(7) ? null : row.GetGuid(7));

    private static async Task<FieldEvent?> Latest(NpgsqlConnection db, NpgsqlTransaction tx, long id) =>
        (await ReadAsync(db, tx, default, """
            SELECT h.id, h.job_id, j.payload->>'booking', j.payload->>'depot', h.revision,
                   h.technician,h.code,h.operation_id
            FROM technician_history h JOIN partner_job j ON h.job_id=j.id
            WHERE job_id=$1 ORDER BY revision DESC LIMIT 1
            """, Parse, id)).SingleOrDefault();

    private static async Task<IResult> Move(long id, Progress input, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await ScalarAsync(db, tx, default, "SELECT id FROM partner_job WHERE id=$1 FOR UPDATE", id);
        var last = await Latest(db, tx, id);
        if (last == null || (last.Code,input.Code) is not (("SET","GO" or "TRAVEL") or ("GO" or "TRAVEL","SITE") or ("SITE","DONE")))
            return Results.Conflict();
        await ExecuteAsync(db, tx, default, """
            INSERT INTO technician_history(job_id,revision,technician,code) VALUES ($1,$2,$3,$4)
            """, id, last.Revision + 1, last.Technician, input.Code);
        var next = await Latest(db, tx, id);
        await tx.CommitAsync();
        return Results.Ok(next);
    }
}
