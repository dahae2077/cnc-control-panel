/*
 * AssemblyInfo.cs - part of GrblPilot real-hardware tests
 *
 * Every test in this assembly talks to the same physical machine. xUnit runs test classes in
 * parallel by default, and two sessions jogging the same axes at once make each other's origin
 * wrong: measured 2026-11-13, the guard-arming test failed with "Axis X is 2.530 mm from the
 * origin" while the status report read <Idle|MPos:0.000,0.000,0.000,0.000> — the machine never
 * moved, two sessions did.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

// One machine, one session at a time. Serialising the whole assembly is the only correct setting
// here: the resource the tests share is physical and the guard envelope is per session.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
