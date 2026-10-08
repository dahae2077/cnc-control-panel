/*
 * WorkCoordinateSystems.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2026, Io Engineering (Terje Io)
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

namespace GrblPilot.Core.GCode;

/// <summary>
/// The work coordinate systems a program can select — G54 to G59, then G59.1 to G59.3 — and the
/// names and numbers they are known by.
/// </summary>
/// <remarks>
/// One <em>system number</em> is used everywhere: 1 for G54 … 6 for G59, 7 for G59.1, 8 for G59.2
/// and 9 for G59.3. It is the number the NGC parameters are laid out by (<c>#5221</c> is G54's X
/// through <c>#5390</c> for G59.3's W) and the number <c>#&lt;_coord_system&gt;</c> reports, so a
/// program and the app count the nine systems the same way.
/// </remarks>
public static class WorkCoordinateSystems
{
    /// <summary>Systems a program can select.</summary>
    public const int Count = 9;

    /// <summary>G54's id in the machine model; every later system is one more.</summary>
    private const int MachineIdOffset = 53;

    /// <summary>System number of a code ("G59.1" is 7), or 0 when it names no such system.</summary>
    public static int IndexOf(string? code) => code?.ToUpperInvariant() switch
    {
        "G54" => 1,
        "G55" => 2,
        "G56" => 3,
        "G57" => 4,
        "G58" => 5,
        "G59" => 6,
        "G59.1" => 7,
        "G59.2" => 8,
        "G59.3" => 9,
        _ => 0
    };

    /// <summary>Code of a system ("G59.1" for 7); empty when the number is not one of them.</summary>
    public static string CodeOf(int index) => index switch
    {
        1 => "G54",
        2 => "G55",
        3 => "G56",
        4 => "G57",
        5 => "G58",
        6 => "G59",
        7 => "G59.1",
        8 => "G59.2",
        9 => "G59.3",
        _ => string.Empty
    };

    /// <summary>Id the machine model stores a system under: 54 for G54 … 62 for G59.3.</summary>
    public static int MachineId(int index) => MachineIdOffset + index;

    /// <summary>System number of a machine-model id, clamped to the systems that exist.</summary>
    public static int IndexOfMachineId(int id) => Math.Clamp(id - MachineIdOffset, 1, Count);
}
