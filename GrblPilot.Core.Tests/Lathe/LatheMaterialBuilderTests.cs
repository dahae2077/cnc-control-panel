/*
 * LatheMaterialBuilderTests.cs - part of ioSender test library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.Core.Tests.Lathe;

/// <summary>
/// Taking a cut off the bar: what each operation leaves behind, and what a run of them adds up to.
/// </summary>
/// <remarks>
/// The console's picture is nothing but this — the material each step leaves — so the assertions are
/// about the outline's own numbers: the diameters at named Z positions, and the fact that what a cut
/// does not reach is untouched. Nothing here needs a controller or a UI.
/// </remarks>
public class LatheMaterialBuilderTests
{
    private readonly LatheMaterialBuilder _builder = new();

    /// <summary>The bar every test starts from: Ø40 sticking 60 mm out of the jaws.</summary>
    private static readonly LatheStock Bar = new(40, 60);

    /// <summary>A hair past a Z, so a reading is taken on one side of a wall rather than at it.</summary>
    private const double Just = 1e-6;

    // ── The bar itself ──────────────────────────────────

    /// <summary>A bar off the rack is a plain cylinder, from the chuck to the free end.</summary>
    [Fact]
    public void ABar_IsAPlainCylinder()
    {
        LatheMaterial material = _builder.From(Bar);

        material.IsUsable.Should().BeTrue();
        material.BackZ.Should().Be(-60, "the bar is held 60 mm out of the jaws");
        material.FreeZ.Should().Be(0, "Z0 is the free end — the face the operator touched off");
        material.MaxDiameter.Should().Be(40);
        material.Bore.Should().BeEmpty("a bar off the rack is solid");
        material.DiameterAt(-30).Should().Be(40);
    }

    /// <summary>Nothing set up is no material, and no cut can conjure one up.</summary>
    [Fact]
    public void NoBar_StaysNoBar()
    {
        LatheMaterial none = _builder.From(LatheStock.None);

        none.IsUsable.Should().BeFalse();
        _builder.Apply(none, LatheOperation.Turning, new LatheParameters())
            .IsUsable.Should().BeFalse("a cut cannot invent material to cut");
    }

    // ── Facing ──────────────────────────────────────────

    /// <summary>Facing takes the free end back by the depth, and only the free end.</summary>
    [Fact]
    public void Facing_TakesTheEndBack()
    {
        LatheMaterial faced = _builder.Apply(_builder.From(Bar), LatheOperation.Facing,
            new LatheParameters { Depth = 2 });

        faced.FreeZ.Should().Be(-2, "the face is 2 mm behind where it was touched off");
        faced.BackZ.Should().Be(-60, "the bar in the jaws has not moved");
        faced.DiameterAt(-2).Should().Be(40);
    }

    /// <summary>
    /// Two facing passes cut twice: the second takes the face the first one left, and a pass that
    /// would not reach it does nothing — the depth is measured from the set-up face, not from the
    /// face the last pass left.
    /// </summary>
    [Fact]
    public void Facing_Twice_CutsTwice_AndAPassBehindItCutsNothing()
    {
        var p = new LatheParameters { Depth = 2 };
        LatheMaterial once = _builder.Apply(_builder.From(Bar), LatheOperation.Facing, p);

        LatheMaterial twice = _builder.Apply(once, LatheOperation.Facing, p with { Depth = 5 });
        twice.FreeZ.Should().Be(-5);

        LatheMaterial shortOfIt = _builder.Apply(twice, LatheOperation.Facing, p);
        shortOfIt.FreeZ.Should().Be(-5, "a 2 mm face cannot undo a 5 mm one");
    }

    // ── Turning ─────────────────────────────────────────

    /// <summary>
    /// A straight turn brings the outside down to one diameter over its length, and leaves a shoulder
    /// square across the bar where the cut stopped.
    /// </summary>
    [Fact]
    public void Turning_BringsTheOutsideDownOverItsLength()
    {
        var p = new LatheParameters { StartDiameter = 20, EndDiameter = 20, Length = 30 };

        LatheMaterial turned = _builder.Apply(_builder.From(Bar), LatheOperation.Turning, p);

        turned.DiameterAt(0).Should().Be(20);
        turned.DiameterAt(-15).Should().Be(20);
        turned.DiameterAt(-30 + Just).Should().Be(20, "the cut reaches its full length");
        turned.DiameterAt(-30 - Just).Should().Be(40, "and stops dead, leaving a shoulder");
        turned.DiameterAt(-45).Should().Be(40, "the bar behind the shoulder is untouched");
        turned.FreeZ.Should().Be(0, "turning does not shorten the bar");
    }

    /// <summary>Two diameters make a taper, and the line between them is straight.</summary>
    [Fact]
    public void Turning_WithTwoDiameters_IsATaper()
    {
        var p = new LatheParameters { StartDiameter = 20, EndDiameter = 10, Length = 30 };

        LatheMaterial tapered = _builder.Apply(_builder.From(Bar), LatheOperation.Turning, p);

        tapered.DiameterAt(0).Should().Be(20);
        tapered.DiameterAt(-15).Should().Be(15, "halfway along a taper is halfway down it");
        tapered.DiameterAt(-30 + Just).Should().BeApproximately(10, 1e-3);
        tapered.DiameterAt(-30 - Just).Should().Be(40, "the taper ends in a shoulder too");
    }

    /// <summary>A turn cannot put material back on: one already at size leaves the bar alone.</summary>
    [Fact]
    public void Turning_ThatRemovesNothing_LeavesTheBarAlone()
    {
        var p = new LatheParameters { StartDiameter = 60, EndDiameter = 60, Length = 30 };

        LatheMaterial unchanged = _builder.Apply(_builder.From(Bar), LatheOperation.Turning, p);

        unchanged.DiameterAt(0).Should().Be(40, "a Ø60 turn cannot make a Ø40 bar bigger");
        unchanged.Profile.Should().HaveCount(2, "nothing was cut, so nothing was added to the outline");
    }

    /// <summary>A step turns to one diameter over a length and leaves the shoulder standing.</summary>
    [Fact]
    public void Profiling_BringsItToOneDiameter_AndLeavesTheShoulder()
    {
        var p = new LatheParameters { EndDiameter = 20, Length = 25 };

        LatheMaterial stepped = _builder.Apply(_builder.From(Bar), LatheOperation.Profiling, p);

        stepped.DiameterAt(-25 + Just).Should().Be(20);
        stepped.DiameterAt(-24).Should().Be(20);
        stepped.DiameterAt(-25 - Just).Should().Be(40, "the shoulder stands where the cut stopped");
        stepped.DiameterAt(-26).Should().Be(40);
    }

    // ── Grooving ────────────────────────────────────────

    /// <summary>A groove is a band brought down to its core, with the walls left square.</summary>
    [Fact]
    public void Grooving_CutsABandToItsCore()
    {
        var p = new LatheParameters { TargetDiameter = 20, Length = 30, GrooveWidth = 6, ToolWidth = 3 };

        LatheMaterial grooved = _builder.Apply(_builder.From(Bar), LatheOperation.Grooving, p);

        grooved.DiameterAt(-30).Should().Be(20, "the near wall is where the length says");
        grooved.DiameterAt(-33).Should().Be(20);
        grooved.DiameterAt(-36 + Just).Should().Be(20, "the far wall is a groove width behind it");
        grooved.DiameterAt(-29).Should().Be(40, "the bar in front of the groove is untouched");
        grooved.DiameterAt(-36 - Just).Should().Be(40, "and so is the bar behind it");
    }

    /// <summary>A core of zero is a parting cut: the same groove, taken to the axis.</summary>
    [Fact]
    public void Parting_TakesTheBandToTheAxis()
    {
        var p = new LatheParameters { TargetDiameter = 0, Length = 30, GrooveWidth = 3, ToolWidth = 3 };

        LatheMaterial parted = _builder.Apply(_builder.From(Bar), LatheOperation.Grooving, p);

        parted.DiameterAt(-31).Should().Be(0);
        parted.DiameterAt(-32).Should().Be(0, "the walls of a parting cut meet on the axis");
    }

    // ── Boring ──────────────────────────────────────────

    /// <summary>A bore is a hole of the finished size, as deep as the cut went.</summary>
    [Fact]
    public void Boring_LeavesAHoleOfTheFinishedSize()
    {
        var p = new LatheParameters { StartDiameter = 10, TargetDiameter = 20, Length = 30 };

        LatheMaterial bored = _builder.Apply(_builder.From(Bar), LatheOperation.Boring, p);

        bored.Bore.Should().HaveCount(2);
        bored.Bore[0].Z.Should().Be(-30, "the hole goes 30 mm in");
        bored.Bore[^1].Z.Should().Be(0, "and opens at the free end");
        bored.Bore.Should().AllSatisfy(point => point.Diameter.Should().Be(20));
        bored.DiameterAt(-15).Should().Be(40, "the outside is not touched by a bore");
    }

    /// <summary>
    /// Boring again opens the hole out to the new size exactly as far as the pass reaches: a bore is
    /// cut from the mouth back, so the stretch the pass covers is the pass's size and nothing of the
    /// hole that was there is left stepped inside it.
    /// </summary>
    [Fact]
    public void Boring_Twice_OpensTheHoleTheWholeWayThePassReaches()
    {
        var first = new LatheParameters { StartDiameter = 10, TargetDiameter = 20, Length = 30 };
        var second = new LatheParameters { StartDiameter = 20, TargetDiameter = 25, Length = 40 };

        LatheMaterial once = _builder.Apply(_builder.From(Bar), LatheOperation.Boring, first);
        LatheMaterial twice = _builder.Apply(once, LatheOperation.Boring, second);

        twice.Bore[0].Diameter.Should().Be(0, "the hole's bottom starts on the axis");
        twice.Bore[1].Z.Should().Be(-40, "the second pass reached 40 mm in");
        twice.Bore.Skip(2).Should().AllSatisfy(point =>
            point.Diameter.Should().Be(25, "and no step of the old Ø20 hole is left inside it"));
    }

    // ── Threading ───────────────────────────────────────

    /// <summary>
    /// A thread is its V: the crest sits on the nominal size and the root stands below it by the
    /// 60° form's height.
    /// </summary>
    [Fact]
    public void Threading_LeavesTheThreadForm()
    {
        var p = new LatheParameters { TargetDiameter = 20, Pitch = 2, Length = 10, ThreadPasses = 4 };

        LatheMaterial threaded = _builder.Apply(_builder.From(Bar), LatheOperation.Threading, p);

        // The 60° ISO external thread's height, 0.6134·P, measured crest to root.
        double root = 20 - 2 * (0.6134 * 2);

        threaded.DiameterAt(-10 + Just).Should().BeApproximately(20, 1e-3,
            "the thread starts on its nominal size");
        threaded.DiameterAt(-9).Should().BeApproximately(root, 1e-9,
            "half a pitch in, the flank is at the root");
        threaded.DiameterAt(-8).Should().BeApproximately(20, 1e-9, "and half a pitch later it is back out");
        threaded.DiameterAt(-10 - Just).Should().Be(40, "the bar the thread was not cut into is there");
    }

    // ── A run of cuts ───────────────────────────────────

    /// <summary>
    /// A sequence is one program: the steps are taken one after another off the <em>same</em> bar, so
    /// facing and then turning leave a face where the facing stopped and a turn that starts at it.
    /// </summary>
    [Fact]
    public void TheSteps_AreCutOffTheSameBarOneAfterAnother()
    {
        LatheParameters settings = Default();
        LatheMaterial material = _builder.From(Bar);

        material = _builder.Apply(material, LatheStep.Facing(2), settings);
        material = _builder.Apply(material, LatheStep.Turning(20, 20, 30), settings);

        material.FreeZ.Should().Be(-2, "the face is where the facing pass left it");
        material.DiameterAt(-2).Should().Be(20, "the turn reaches the faced end");
        material.DiameterAt(-45).Should().Be(40, "and stops where its length says");
    }

    /// <summary>A move, the spindle or a note cuts nothing — they are steps all the same.</summary>
    [Fact]
    public void TheOtherSteps_LeaveTheMaterialAlone()
    {
        LatheParameters settings = Default();
        LatheMaterial material = _builder.From(Bar);

        LatheMaterial after = _builder.Apply(material, LatheStep.Rapid(44, 2), settings);
        after = _builder.Apply(after, LatheStep.SpindleOn(800), settings);
        after = _builder.Apply(after, LatheStep.Dwell(1), settings);
        after = _builder.Apply(after, LatheStep.Comment("check the chuck"), settings);

        after.Should().Be(material);
    }

    /// <summary>The settings every cut shares, with the defaults a wizard uses.</summary>
    private static LatheParameters Default() => new();
}
