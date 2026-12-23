using System;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class PipelineEngineTests
{
    [Fact]
    public void ParallelForking_NodeCompletionTriggersBranchAAndBranchB()
    {
        var engine = new PipelineEngine();
        Guid start = engine.CreateNode("Start", TimeSpan.FromSeconds(10));
        Guid branchA = engine.CreateNode("Branch 2A", TimeSpan.FromSeconds(20));
        Guid branchB = engine.CreateNode("Branch 2B", TimeSpan.FromSeconds(30));

        engine.ConnectNodes(start, branchA);
        engine.ConnectNodes(start, branchB);

        engine.StartNode(start);
        engine.CompleteStepEarly(start);

        var a = engine.GetNode(branchA);
        var b = engine.GetNode(branchB);

        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.Equal(PipelineNodeStatus.Running, a.Status);
        Assert.Equal(PipelineNodeStatus.Running, b.Status);
    }

    [Fact]
    public void JoinNode_WaitsForBothParentsToComplete()
    {
        var engine = new PipelineEngine();
        Guid parent1 = engine.CreateNode("Parent 1", TimeSpan.FromSeconds(10));
        Guid parent2 = engine.CreateNode("Parent 2", TimeSpan.FromSeconds(10));
        Guid joinNode = engine.CreateNode("Join Step 3", TimeSpan.FromSeconds(15));

        engine.ConnectNodes(parent1, joinNode);
        engine.ConnectNodes(parent2, joinNode);

        engine.StartNode(parent1);
        engine.CompleteStepEarly(parent1);

        // Join node must still be IDLE because parent2 is not completed yet
        var joinBefore = engine.GetNode(joinNode);
        Assert.Equal(PipelineNodeStatus.Idle, joinBefore!.Status);

        // Complete parent2
        engine.StartNode(parent2);
        engine.CompleteStepEarly(parent2);

        // Join node must now auto-start to RUNNING
        var joinAfter = engine.GetNode(joinNode);
        Assert.Equal(PipelineNodeStatus.Running, joinAfter!.Status);
    }

    [Fact]
    public void DeltaTimeRecovery_AdvancesNodesAndCompletesExpiredSteps()
    {
        var engine = new PipelineEngine();
        Guid n1 = engine.CreateNode("Step 1", TimeSpan.FromMinutes(2));
        Guid n2 = engine.CreateNode("Step 2", TimeSpan.FromMinutes(5));

        engine.ConnectNodes(n1, n2);
        engine.StartNode(n1);

        // Simulate 3 minutes delta time elapsed while app was closed
        engine.EvaluateDeltaTime(TimeSpan.FromMinutes(3));

        var item1 = engine.GetNode(n1);
        var item2 = engine.GetNode(n2);

        Assert.Equal(PipelineNodeStatus.Completed, item1!.Status);
        Assert.Equal(PipelineNodeStatus.Running, item2!.Status);
    }

    [Fact]
    public void CompleteStepEarly_AlreadyCompleted_DoesNotFireEventTwice()
    {
        var engine = new PipelineEngine();
        Guid n1 = engine.CreateNode("Step 1", TimeSpan.FromSeconds(30));

        int eventCount = 0;
        engine.OnNodeCompleted += _ => eventCount++;

        engine.StartNode(n1);
        engine.CompleteStepEarly(n1);
        engine.CompleteStepEarly(n1);

        Assert.Equal(1, eventCount);
    }

    [Fact]
    public void OnNodeCompleted_InvokedOutsideLock_AllowsReentry()
    {
        var engine = new PipelineEngine();
        Guid n1 = engine.CreateNode("Step 1", TimeSpan.FromSeconds(10));
        PipelineNodeItem? fetchedInsideHandler = null;

        engine.OnNodeCompleted += completed =>
        {
            fetchedInsideHandler = engine.GetNode(completed.Id);
        };

        engine.StartNode(n1);
        engine.CompleteStepEarly(n1);

        Assert.NotNull(fetchedInsideHandler);
        Assert.Equal(PipelineNodeStatus.Completed, fetchedInsideHandler.Status);
    }

    [Fact]
    public void ConnectNodes_Cycle_ReturnsFalse()
    {
        var engine = new PipelineEngine();
        Guid a = engine.CreateNode("A", TimeSpan.FromSeconds(10));
        Guid b = engine.CreateNode("B", TimeSpan.FromSeconds(10));

        Assert.True(engine.ConnectNodes(a, b));
        Assert.False(engine.ConnectNodes(b, a));
        Assert.False(engine.ConnectNodes(a, a));
    }

    [Fact]
    public void RestoreGraph_OnNodeCompleted_InvokedOutsideLock_AllowsReentry()
    {
        var engine = new PipelineEngine();
        Guid id = Guid.NewGuid();
        var loaded = new System.Collections.Generic.List<PipelineNodeItem>
        {
            new(id, "Step 1", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5), 50,
                PipelineNodeStatus.Running, 0, 0, System.Array.Empty<Guid>(), System.Array.Empty<Guid>(), "", "", "Alert_01")
        };

        bool handlerCompleted = false;
        engine.OnNodeCompleted += completed =>
        {
            var fetched = System.Threading.Tasks.Task.Run(() => engine.GetNode(completed.Id)).GetAwaiter().GetResult();
            handlerCompleted = fetched != null && fetched.Status == PipelineNodeStatus.Completed;
        };

        engine.RestoreGraph(loaded, new System.Collections.Generic.List<(Guid, Guid)>(), backgroundDeltaSeconds: 10);
        Assert.True(handlerCompleted);
    }
}