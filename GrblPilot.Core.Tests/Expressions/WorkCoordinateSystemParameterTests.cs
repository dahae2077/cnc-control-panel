using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Machine;

namespace GrblPilot.Core.Tests.Expressions;

/// <summary>
/// The worksheet parameters a program can read: #5221..#5230 are G54's X..W, #5241.. G55's,
/// on to #5381..#5390 for G59.3. They all read zero before: the index a parameter number maps
/// to was not the convention the machine view expected, so nothing ever came back.
/// </summary>
public class WorkCoordinateSystemParameterTests
{
    [Fact]
    public void WorkOffsetParameters_ReadTheOffsetsTheControllerReported()
    {
        var offsets = new WorkOffsetSource();
        offsets.SetOffset(1, new Point3D(10d, 20d, 30d));   // G54
        offsets.SetOffset(7, new Point3D(-1d, 0d, 0d));     // G59.1

        var evaluator = new NGCExpr(new MachineStateView(new MachineState(), offsets));

        evaluator.GetNumberedParameter(5221).Should().Be(10d, "#5221 is G54's X");
        evaluator.GetNumberedParameter(5222).Should().Be(20d, "#5222 is G54's Y");
        evaluator.GetNumberedParameter(5241).Should().Be(0d, "#5241 is G55's X, which was not reported");
        evaluator.GetNumberedParameter(5341).Should().Be(-1d, "#5341 is G59.1's X");
    }
}
