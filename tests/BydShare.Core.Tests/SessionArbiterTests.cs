using BydShare.Core;

namespace BydShare.Core.Tests;

public class SessionArbiterTests
{
    private static SessionArbiter NewArbiter() => new(TimeSpan.FromSeconds(4));

    [Fact]
    public void FirstClient_IsAdmittedAsIdle()
    {
        var a = NewArbiter().Admit(false, 0);
        Assert.True(a.Admitted);
        Assert.Equal(AdmitReason.Idle, a.Reason);
        Assert.NotEqual(0, a.SessionId);
    }

    [Fact]
    public void SecondClient_WhileOwnerIsAlive_IsRefusedBusy()
    {
        var arbiter = NewArbiter();
        var first = arbiter.Admit(false, 0);
        arbiter.Touch(first.SessionId, 1500);
        var second = arbiter.Admit(false, 2000);
        Assert.False(second.Admitted);
        Assert.Equal(AdmitReason.Busy, second.Reason);
        Assert.Equal(first.SessionId, arbiter.ActiveId);
    }

    [Fact]
    public void SecondClient_AfterOwnerWentSilent_ReplacesIt()
    {
        var arbiter = NewArbiter();
        var first = arbiter.Admit(false, 0);
        arbiter.Touch(first.SessionId, 1000);
        Assert.False(arbiter.Admit(false, 5000).Admitted); // 4000 ms of silence is not yet "more than" the limit
        var second = arbiter.Admit(false, 5001);
        Assert.True(second.Admitted);
        Assert.Equal(AdmitReason.Stale, second.Reason);
        Assert.Equal(second.SessionId, arbiter.ActiveId);
    }

    [Fact]
    public void Takeover_ReplacesALiveOwner()
    {
        var arbiter = NewArbiter();
        var first = arbiter.Admit(false, 0);
        arbiter.Touch(first.SessionId, 100);
        var second = arbiter.Admit(true, 200);
        Assert.True(second.Admitted);
        Assert.Equal(AdmitReason.Takeover, second.Reason);
        Assert.NotEqual(first.SessionId, second.SessionId);
    }

    [Fact]
    public void Takeover_OnAnIdleArbiter_IsJustIdle()
    {
        Assert.Equal(AdmitReason.Idle, NewArbiter().Admit(true, 0).Reason);
    }

    [Fact]
    public void ReleasedSession_MakesRoomForTheNextClient()
    {
        var arbiter = NewArbiter();
        var first = arbiter.Admit(false, 0);
        arbiter.Release(first.SessionId);
        Assert.Equal(0, arbiter.ActiveId);
        Assert.True(arbiter.Admit(false, 10).Admitted);
    }

    [Fact]
    public void LateReleaseOrTouch_FromAReplacedSession_DoesNotAffectTheSuccessor()
    {
        var arbiter = NewArbiter();
        var first = arbiter.Admit(false, 0);
        var second = arbiter.Admit(true, 10);
        arbiter.Release(first.SessionId);
        Assert.Equal(second.SessionId, arbiter.ActiveId);

        // A touch from the evicted session must not keep the successor alive either.
        arbiter.Touch(first.SessionId, 9000);
        Assert.True(arbiter.Admit(false, 4500).Admitted); // second has been silent since 10 ms
    }

    [Fact]
    public void RacingNewcomers_AreOrdered_OnlyOneIsAdmitted()
    {
        var arbiter = NewArbiter();
        var admitted = 0;
        Parallel.For(0, 32, _ => { if (arbiter.Admit(false, 0).Admitted) Interlocked.Increment(ref admitted); });
        Assert.Equal(1, admitted);
    }

    /// <summary>Two receivers, both pinging every 2 s over 10 simulated minutes: the owner must never change.</summary>
    [Fact]
    public void Simulation_TwoPingingClients_NeverFlap()
    {
        var arbiter = NewArbiter();
        var clients = new[] { new SimClient(), new SimClient() };
        long owner = 0;
        int ownerChanges = 0, refusals = 0;

        for (long now = 0; now <= 600_000; now += 100)
        {
            foreach (var c in clients)
            {
                if (c.SessionId != 0)
                {
                    if (arbiter.ActiveId != c.SessionId) { c.SessionId = 0; c.NextAttempt = now; } // was replaced
                    else if (now >= c.NextPing) { arbiter.Touch(c.SessionId, now); c.NextPing = now + 2000; }
                }
                else if (now >= c.NextAttempt)
                {
                    var admission = arbiter.Admit(takeover: false, now);
                    if (admission.Admitted) { c.SessionId = admission.SessionId; c.NextPing = now + 2000; }
                    else { refusals++; c.NextAttempt = now + 5000; } // slow retry on Busy
                }
            }
            if (arbiter.ActiveId != owner) { owner = arbiter.ActiveId; ownerChanges++; }
        }

        Assert.Equal(1, ownerChanges); // the very first admission only
        Assert.True(refusals > 50);    // the loser kept knocking politely, every 5 s
    }

    /// <summary>The same simulation with the old behaviour (everyone takes over) flaps constantly: proves the test has teeth.</summary>
    [Fact]
    public void Simulation_AlwaysTakingOver_Flaps_ProvingTheTestHasTeeth()
    {
        var arbiter = NewArbiter();
        var clients = new[] { new SimClient(), new SimClient() };
        long owner = 0;
        int ownerChanges = 0;

        for (long now = 0; now <= 60_000; now += 100)
        {
            foreach (var c in clients)
            {
                if (c.SessionId != 0 && arbiter.ActiveId != c.SessionId) { c.SessionId = 0; c.NextAttempt = now + 500; }
                else if (c.SessionId == 0 && now >= c.NextAttempt)
                {
                    c.SessionId = arbiter.Admit(takeover: true, now).SessionId;
                }
            }
            if (arbiter.ActiveId != owner) { owner = arbiter.ActiveId; ownerChanges++; }
        }
        Assert.True(ownerChanges > 20);
    }

    [Fact]
    public void Simulation_OwnerVanishes_SuccessorIsAdmittedWithinStaleLimitPlusOneRetry()
    {
        var arbiter = NewArbiter();
        var a = arbiter.Admit(false, 0);
        long lastPing = 0;
        for (long now = 0; now <= 10_000; now += 2000)
        {
            arbiter.Touch(a.SessionId, now);
            lastPing = now;
        }
        // The car is switched off right after t = 10 s without a FIN; B retries every 5 s.
        long bAdmittedAt = -1;
        for (long now = 10_000; now <= 40_000; now += 5000)
        {
            if (arbiter.Admit(false, now).Admitted) { bAdmittedAt = now; break; }
        }
        Assert.True(bAdmittedAt > 0);
        Assert.True(bAdmittedAt - lastPing <= 4000 + 5000);
    }

    [Fact]
    public void Simulation_UserTakeover_SwitchesOnceAndTheEvictedClientDoesNotFightBack()
    {
        var arbiter = NewArbiter();
        var a = new SimClient();
        var b = new SimClient();
        int ownerChanges = 0;
        long owner = 0;

        for (long now = 0; now <= 120_000; now += 100)
        {
            foreach (var c in new[] { a, b })
            {
                if (c.SessionId != 0 && arbiter.ActiveId != c.SessionId) { c.SessionId = 0; c.NextAttempt = now; }
                if (c.SessionId != 0)
                {
                    if (now >= c.NextPing) { arbiter.Touch(c.SessionId, now); c.NextPing = now + 2000; }
                }
                else if (now >= c.NextAttempt)
                {
                    bool takeover = c == b && now >= 30_000 && !c.DidTakeover; // the user taps the takeover button once on B
                    var admission = arbiter.Admit(takeover, now);
                    if (takeover) c.DidTakeover = true;
                    if (admission.Admitted) { c.SessionId = admission.SessionId; c.NextPing = now + 2000; }
                    else c.NextAttempt = now + 5000;
                }
            }
            if (arbiter.ActiveId != owner) { owner = arbiter.ActiveId; ownerChanges++; }
        }

        Assert.Equal(2, ownerChanges); // A at the start, then B after the single takeover
        Assert.Equal(b.SessionId, arbiter.ActiveId);
    }

    private sealed class SimClient
    {
        public long SessionId;
        public long NextPing;
        public long NextAttempt;
        public bool DidTakeover;
    }
}
