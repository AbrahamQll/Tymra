using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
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

        var joinBefore = engine.GetNode(joinNode);
        Assert.Equal(PipelineNodeStatus.Idle, joinBefore!.Status);

        engine.StartNode(parent2);
        engine.CompleteStepEarly(parent2);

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

        engine.EvaluateDeltaTime(TimeSpan.FromMinutes(3));

        var item1 = engine.GetNode(n1);
        var item2 = engine.GetNode(n2);

        Assert.Equal(PipelineNodeStatus.Completed, item1!.Status);
        Assert.Equal(PipelineNodeStatus.Running, item2!.Status);
        Assert.True(item2.RemainingDuration <= TimeSpan.FromMinutes(4));
        Assert.True(item2.RemainingDuration > TimeSpan.FromMinutes(3.9));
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
    public void OnNodeCompleted_InvokedOutsideLock_AllowsCrossThreadReentryWithoutDeadlock()
    {
        var engine = new PipelineEngine();
        Guid n1 = engine.CreateNode("Step 1", TimeSpan.FromSeconds(10));
        PipelineNodeItem? fetchedFromOtherThread = null;
        bool completedInTime = false;

        engine.OnNodeCompleted += completed =>
        {
            // Calling from ANOTHER thread would deadlock if OnNodeCompleted were fired while holding _lock
            var task = Task.Run(() => engine.GetNode(completed.Id));
            completedInTime = task.Wait(TimeSpan.FromSeconds(2));
            if (completedInTime)
            {
                fetchedFromOtherThread = task.Result;
            }
        };

        engine.StartNode(n1);
        engine.CompleteStepEarly(n1);

        Assert.True(completedInTime, "Cross-thread GetNode deadlocked inside OnNodeCompleted handler.");
        Assert.NotNull(fetchedFromOtherThread);
        Assert.Equal(PipelineNodeStatus.Completed, fetchedFromOtherThread.Status);
    }

    [Fact]
    public void PauseNode_OnAlreadyElapsedRunningNode_CompletesAndCascadesInsteadOfWedging()
    {
        var engine = new PipelineEngine();
        Guid parent = engine.CreateNode("Quick Parent", TimeSpan.FromMilliseconds(30));
        Guid child = engine.CreateNode("Child", TimeSpan.FromSeconds(60));
        engine.ConnectNodes(parent, child);

        var completedIds = new List<Guid>();
        engine.OnNodeCompleted += item => completedIds.Add(item.Id);

        engine.StartNode(parent);
        Thread.Sleep(60);

        engine.PauseNode(parent);

        var parentItem = engine.GetNode(parent)!;
        var childItem = engine.GetNode(child)!;

        Assert.Equal(PipelineNodeStatus.Completed, parentItem.Status);
        Assert.Equal(TimeSpan.Zero, parentItem.RemainingDuration);
        Assert.Contains(parent, completedIds);
        Assert.Equal(PipelineNodeStatus.Running, childItem.Status);
    }

    [Fact]
    public void EvaluateDeltaTime_PreservesLiveElapsedAndCompletesZeroDurationChildren()
    {
        var engine = new PipelineEngine();
        Guid n1 = engine.CreateNode("Step 1", TimeSpan.FromSeconds(10));
        Guid zeroChild = engine.CreateNode("Zero Gate", TimeSpan.Zero);
        Guid grandChild = engine.CreateNode("Grandchild", TimeSpan.FromSeconds(30));

        engine.ConnectNodes(n1, zeroChild);
        engine.ConnectNodes(zeroChild, grandChild);

        engine.StartNode(n1);
        Thread.Sleep(50);

        // Exact delta of 10s (plus ~50ms live elapsed) finishes n1 and must immediately complete 0-duration child
        engine.EvaluateDeltaTime(TimeSpan.FromSeconds(10));

        Assert.Equal(PipelineNodeStatus.Completed, engine.GetNode(n1)!.Status);
        Assert.Equal(PipelineNodeStatus.Completed, engine.GetNode(zeroChild)!.Status);
        Assert.Equal(PipelineNodeStatus.Running, engine.GetNode(grandChild)!.Status);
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
    public void RestoreGraph_RejectsCyclesClampsNegativeRemainingAndNormalizesSound()
    {
        var engine = new PipelineEngine();
        Guid a = Guid.NewGuid();
        Guid b = Guid.NewGuid();

        var loaded = new List<PipelineNodeItem>
        {
            new(a, "A", TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(-5), 0, PipelineNodeStatus.Idle, 0, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "   "),
            new(b, "B", TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30), 0, PipelineNodeStatus.Idle, 100, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Chime")
        };

        var connections = new List<(Guid, Guid)>
        {
            (a, b),
            (b, a), // Cycle -> rejected
            (a, a)  // Self-loop -> rejected
        };

        engine.RestoreGraph(loaded, connections, backgroundDeltaSeconds: 0);

        var nodeA = engine.GetNode(a)!;
        var nodeB = engine.GetNode(b)!;

        Assert.Equal(TimeSpan.Zero, nodeA.RemainingDuration);
        Assert.Equal("Alert_01", nodeA.SoundName);
        Assert.Single(engine.GetAllConnections());
        Assert.Contains(b, nodeA.TargetNodeIds);
        Assert.Empty(nodeB.TargetNodeIds);
    }

    [Fact]
    public void RestoreGraphWithTimestamps_AppliesPerNodeOfflineCatchUpAccurately()
    {
        var engine = new PipelineEngine();
        Guid branchA = Guid.NewGuid();
        Guid branchB = Guid.NewGuid();
        Guid afterA = Guid.NewGuid();

        long nowUnix = 1_700_001_000;
        // branchA had 100s remaining at now-150 (finished 50s ago -> cascades into afterA with 50s elapsed!)
        // branchB had 100s remaining at now-40 (should still have 60s remaining!)
        var loaded = new List<PipelineNodeItem>
        {
            new(branchA, "Branch A", TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(100), 0, PipelineNodeStatus.Running, 0, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Alert_01"),
            new(branchB, "Branch B", TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(100), 0, PipelineNodeStatus.Running, 0, 100, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Alert_01"),
            new(afterA, "After A", TimeSpan.FromSeconds(120), TimeSpan.FromSeconds(120), 0, PipelineNodeStatus.Idle, 200, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Alert_01")
        };

        var connections = new List<(Guid, Guid)> { (branchA, afterA) };
        var timestamps = new Dictionary<Guid, long>
        {
            [branchA] = nowUnix - 150,
            [branchB] = nowUnix - 40,
            [afterA] = nowUnix - 200
        };

        engine.RestoreGraphWithTimestamps(loaded, connections, timestamps, nowUnix);

        var itemA = engine.GetNode(branchA)!;
        var itemB = engine.GetNode(branchB)!;
        var itemAfterA = engine.GetNode(afterA)!;

        Assert.Equal(PipelineNodeStatus.Completed, itemA.Status);
        Assert.Equal(PipelineNodeStatus.Running, itemB.Status);
        Assert.InRange(itemB.RemainingDuration.TotalSeconds, 58.0, 60.5);

        Assert.Equal(PipelineNodeStatus.Running, itemAfterA.Status);
        Assert.InRange(itemAfterA.RemainingDuration.TotalSeconds, 68.0, 70.5);
    }

    [Fact]
    public void RestoreGraph_OnNodeCompleted_InvokedOutsideLock_AllowsCrossThreadReentry()
    {
        var engine = new PipelineEngine();
        Guid id = Guid.NewGuid();
        var loaded = new List<PipelineNodeItem>
        {
            new(id, "Step 1", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5), 50,
                PipelineNodeStatus.Running, 0, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Alert_01")
        };

        bool handlerCompleted = false;
        engine.OnNodeCompleted += completed =>
        {
            var task = Task.Run(() => engine.GetNode(completed.Id));
            if (task.Wait(TimeSpan.FromSeconds(2)))
            {
                handlerCompleted = task.Result != null && task.Result.Status == PipelineNodeStatus.Completed;
            }
        };

        engine.RestoreGraph(loaded, new List<(Guid, Guid)>(), backgroundDeltaSeconds: 10);
        Assert.True(handlerCompleted);
    }

    [Fact]
    public void CreateNode_WithExistingCustomId_CleansUpDanglingReferences()
    {
        var engine = new PipelineEngine();
        Guid a = engine.CreateNode("A", TimeSpan.FromSeconds(10));
        Guid b = engine.CreateNode("B", TimeSpan.FromSeconds(10));
        Assert.True(engine.ConnectNodes(a, b));

        // Overwrite node B with same ID
        engine.CreateNode("B Replaced", TimeSpan.FromSeconds(20), customId: b);

        var itemA = engine.GetNode(a)!;
        Assert.Empty(itemA.TargetNodeIds);
        Assert.Empty(engine.GetAllConnections());
    }

    [Fact]
    public void MultiInput_FirstInputContinue_StartsOnFirstAndIgnoresSecondWhileRunning()
    {
        var engine = new PipelineEngine();
        Guid p1 = engine.CreateNode("Input 1", TimeSpan.FromSeconds(10));
        Guid p2 = engine.CreateNode("Input 2", TimeSpan.FromSeconds(30));
        Guid target = engine.CreateNode("Target", TimeSpan.FromSeconds(60));

        engine.ConnectNodes(p1, target);
        engine.ConnectNodes(p2, target);
        engine.SetTriggerMode(target, PipelineTriggerMode.FirstInputContinue);

        engine.StartNode(p1);
        engine.StartNode(p2);

        // After 10s: p1 finishes -> target starts (60s remaining), p2 has 20s remaining
        engine.EvaluateDeltaTime(TimeSpan.FromSeconds(10));
        Assert.Equal(PipelineNodeStatus.Running, engine.GetNode(target)!.Status);

        // After 20s more (total 30s): p2 finishes -> target should CONTINUE (40s remaining), NOT restart to 60s
        engine.EvaluateDeltaTime(TimeSpan.FromSeconds(20));
        var tItem = engine.GetNode(target)!;
        Assert.Equal(PipelineNodeStatus.Running, tItem.Status);
        Assert.InRange(tItem.RemainingDuration.TotalSeconds, 38.5, 40.5);
    }

    [Fact]
    public void MultiInput_FirstInputRestart_RestartsTargetFromFullDurationWhenSecondCompletes()
    {
        var engine = new PipelineEngine();
        Guid p1 = engine.CreateNode("Input 1", TimeSpan.FromSeconds(10));
        Guid p2 = engine.CreateNode("Input 2", TimeSpan.FromSeconds(30));
        Guid target = engine.CreateNode("Target", TimeSpan.FromSeconds(60));

        engine.ConnectNodes(p1, target);
        engine.ConnectNodes(p2, target);
        engine.SetTriggerMode(target, PipelineTriggerMode.FirstInputRestart);

        engine.StartNode(p1);
        engine.StartNode(p2);

        // After 10s: p1 finishes -> target starts
        engine.EvaluateDeltaTime(TimeSpan.FromSeconds(10));
        Assert.Equal(PipelineNodeStatus.Running, engine.GetNode(target)!.Status);

        // After 20s more: p2 finishes -> target RESTARTS back to full 60s!
        engine.EvaluateDeltaTime(TimeSpan.FromSeconds(20));
        var tItem = engine.GetNode(target)!;
        Assert.Equal(PipelineNodeStatus.Running, tItem.Status);
        Assert.InRange(tItem.RemainingDuration.TotalSeconds, 58.5, 60.5);
    }

    [Fact]
    public void MultiInput_FirstInputRestart_RestartsEvenIfTargetAlreadyCompleted()
    {
        var engine = new PipelineEngine();
        Guid p1 = engine.CreateNode("Input 1", TimeSpan.FromSeconds(10));
        Guid p2 = engine.CreateNode("Input 2", TimeSpan.FromSeconds(40));
        Guid target = engine.CreateNode("Short Target", TimeSpan.FromSeconds(15));

        engine.ConnectNodes(p1, target);
        engine.ConnectNodes(p2, target);
        engine.SetTriggerMode(target, PipelineTriggerMode.FirstInputRestart);

        engine.StartNode(p1);
        engine.StartNode(p2);

        // After 30s: p1 finished at 10s, target finished at 25s (Completed), p2 still running (10s left)
        engine.EvaluateDeltaTime(TimeSpan.FromSeconds(30));
        Assert.Equal(PipelineNodeStatus.Completed, engine.GetNode(target)!.Status);

        // After 10s more: p2 finishes at 40s -> target restarts from full 15s!
        engine.EvaluateDeltaTime(TimeSpan.FromSeconds(10));
        var tItem = engine.GetNode(target)!;
        Assert.Equal(PipelineNodeStatus.Running, tItem.Status);
        Assert.InRange(tItem.RemainingDuration.TotalSeconds, 13.5, 15.5);
    }
}