public sealed partial class EngagementTests
{
    [Fact]
    public async Task EvidenceRevisionIsImmutableAndNormalizedRetriesDoNotDuplicateIt()
    {
        await Store.Import(Team,EngagementImport.Fixture(Team),false);
        var original = await Store.Evidence(Team,"WL-042",new("B",[new("L01",12000),new("L02",8000)],"Imported bank schedule"),"wattle-preparer");
        var repeat = await Store.Evidence(Team,"WL-042",new("B",[new("L02",8000),new("L01",12000)],"Reordered"),"wattle-preparer");
        var newer = await Store.Evidence(Team,"WL-042",new("B",[new("L01",10000),new("L02",10000)],"Replacement bank schedule"),"wattle-preparer");
        Assert.Equal(original.Revision,repeat.Revision);
        Assert.Equal(original.Digest,repeat.Digest);
        Assert.Equal("B2",newer.Revision);
        Assert.NotEqual(original.Digest,newer.Digest);
        var row = Assert.Single((await Store.Read(Team)).Cases.Where(c=>c.Id=="WL-042"));
        Assert.Equal(new[] { "B1","B2" },row.Documents.Select(d=>d.Revision));
        Assert.Equal(original.Digest,row.Documents[0].Digest);
        Assert.Equal(original.Lines,row.Documents[0].Lines);
        Assert.Equal(["F"],row.Tasks.Single(t=>t.Id=="fees").Dependencies);
    }
}
