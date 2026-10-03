/*
 * ViewerProgramLoader.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Tokens;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Default <see cref="IViewerProgramLoader"/>: parse the lines into tokens, then hand them to the
/// geometry builder.
/// </summary>
/// <remarks>
/// The parser is taken from <paramref name="parserFactory"/> for every load. A parser carries the
/// modal state of the block it last read, so a shared instance would mix two programs — and a
/// load runs on a background thread.
/// </remarks>
public sealed class ViewerProgramLoader : IViewerProgramLoader
{
    private readonly Func<IGCodeParser> _parserFactory;
    private readonly IGCodeGeometryBuilder _geometryBuilder;

    public ViewerProgramLoader(Func<IGCodeParser> parserFactory, IGCodeGeometryBuilder geometryBuilder)
    {
        _parserFactory = parserFactory ?? throw new ArgumentNullException(nameof(parserFactory));
        _geometryBuilder = geometryBuilder ?? throw new ArgumentNullException(nameof(geometryBuilder));
    }

    /// <inheritdoc/>
    public ToolpathGeometry Load(IReadOnlyList<string> lines, IGCodeViewerConfig config)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(config);

        if (lines.Count == 0)
            return ToolpathGeometry.Empty;

        IGCodeParser parser = _parserFactory();
        var tokens = new List<GCodeToken>(lines.Count);

        foreach (string line in lines)
        {
            // A line that cannot be parsed contributes nothing; the rest of the program still
            // draws, which is what a viewer is for.
            foreach (GCodeToken token in parser.ParseBlock(line).Tokens)
                tokens.Add(token);
        }

        return _geometryBuilder.Build(tokens, config);
    }
}
