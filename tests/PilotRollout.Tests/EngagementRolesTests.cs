public sealed partial class EngagementTests
{
    [Fact]
    public void PersonaIsResolvedServerSideAndScopedToItsTeam()
    {
        Assert.Equal("preparer",EngagementActor.InTeam("wattle","wattle-preparer").Role);
        Assert.Equal("reviewer",EngagementActor.InTeam("wattle","wattle-sam","reviewer").Role);
        Assert.Equal("partner",EngagementActor.InTeam("wattle","wattle-partner","partner").Role);
        Assert.Equal(403,Assert.Throws<EngagementError>(() => EngagementActor.InTeam("wattle","banksia-sam")).Status);
        Assert.Equal(403,Assert.Throws<EngagementError>(() => EngagementActor.InTeam("wattle","wattle-preparer","reviewer")).Status);
        Assert.Equal(403,Assert.Throws<EngagementError>(() => EngagementActor.InTeam("wattle","partner")).Status);
    }
}
