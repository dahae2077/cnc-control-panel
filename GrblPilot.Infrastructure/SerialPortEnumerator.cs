/*
 * SerialPortEnumerator.cs - part of ioSender Infrastructure library
 *
 * v0.01 / 2025-07-11 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2018-2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.IO.Ports;

namespace GrblPilot.Infrastructure;

/// <summary>
/// Port name with optional friendly description.
/// </summary>
public class ComPort
{
    public ComPort() { }

    public ComPort(string name)
    {
        Name = FullName = name;
    }

    public string Name { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
}

/// <summary>
/// Helper to enumerate available serial ports with friendly names via WMI.
/// </summary>
public static class SerialPortEnumerator
{
    /// <summary>
    /// Returns a list of available COM ports, trying to resolve friendly names via WMI (Windows only).
    /// </summary>
    public static List<ComPort> GetPorts()
    {
        var result = new List<ComPort>();
        var portNames = SerialPort.GetPortNames();

        if (portNames.Length == 0)
            return result;

        Array.Sort(portNames);

        if (OperatingSystem.IsWindows())
        {
#pragma warning disable CA1416
            try
            {
                using var searcher = new System.Management.ManagementObjectSearcher(
                    "SELECT * FROM Win32_PnPEntity WHERE Caption like '%(COM%'");

                var ports = searcher.Get().Cast<System.Management.ManagementBaseObject>()
                    .Select(p => p["Caption"]?.ToString() ?? string.Empty)
                    .ToList();

                foreach (var name in portNames)
                {
                    var fullName = ports.FirstOrDefault(s => s.Contains($"({name})"));
                    if (fullName != null)
                    {
                        var friendly = fullName[(fullName.IndexOf("(COM") + 1)..].Trim().TrimEnd(')');
                        result.Add(new ComPort(friendly)
                        {
                            FullName = friendly + " - " + fullName.Replace($"({name})", string.Empty).Trim()
                        });
                    }
                    else
                    {
                        result.Add(new ComPort(name));
                    }
                }
            }
            catch
            {
                foreach (var name in portNames)
                    result.Add(new ComPort(name));
            }
#pragma warning restore CA1416
        }
        else
        {
            foreach (var name in portNames)
                result.Add(new ComPort(name));
        }

        return result;
    }
}
