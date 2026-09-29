/*
 * JobRunner.cs - part of ioSender Core library
 *
 * Minimal IJobRunner implementation — drives GCode job execution.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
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

namespace ioSender.Core.Job;

/// <summary>
/// Minimal job runner. Loads a GCode file and steps through lines.
/// Full implementation will integrate with IGrblProtocol for streaming.
/// </summary>
public sealed class JobRunner : IJobRunner
{
    private readonly List<string> _lines = new();
    private int _currentLine;

    public JobState State { get; private set; } = JobState.Idle;
    public int CurrentLine => _currentLine;

    public event EventHandler<JobState>? StateChanged;
#pragma warning disable CS0067
    public event EventHandler<int>? LineCompleted;
#pragma warning restore CS0067

    public Task LoadFileAsync(string path, CancellationToken ct = default)
    {
        _lines.Clear();
        _lines.AddRange(File.ReadAllLines(path));
        _currentLine = 0;
        SetState(JobState.Idle);
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        SetState(JobState.Running);
        return Task.CompletedTask;
    }

    public Task PauseAsync(CancellationToken ct = default)
    {
        if (State == JobState.Running)
            SetState(JobState.Paused);
        return Task.CompletedTask;
    }

    public Task ResumeAsync(CancellationToken ct = default)
    {
        if (State == JobState.Paused)
            SetState(JobState.Running);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        SetState(JobState.Idle);
        _currentLine = 0;
        return Task.CompletedTask;
    }

    private void SetState(JobState newState)
    {
        if (State == newState) return;
        State = newState;
        StateChanged?.Invoke(this, newState);
    }
}
