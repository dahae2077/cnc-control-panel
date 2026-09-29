/*
 * BasicConfigControl.xaml.cs - part of CNC Controls library
 *
 * v0.09 / 2020-02-28 / Io Engineering (Terje Io)
 *
 */

/*

Copyright (c) 2020, Io Engineering (Terje Io)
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

using System.Windows.Controls;

namespace CNC.Controls
{
    /// <summary>
    /// Interaction logic for BasicConfigControl.xaml
    /// </summary>
    public partial class BasicConfigControl : UserControl
    {
        public BasicConfigControl()
        {
            InitializeComponent();

            grpBasic.Header = "기본";
            lblTheme.Content = "테마:";

            nudResetDelay.Label = "리셋 지연:";
            nudResetDelay.ToolTip = "통신 시작 전 컨트롤러 부팅 완료 대기 시간.";
            nudPollInterval.Label = "폴링 간격:";
            nudPollInterval.ToolTip = "컨트롤러로 상태 요청 전송 간격.";
            nudMaxBuffer.Label = "최대 버퍼:";
            nudMaxBuffer.ToolTip = "사용할 최대 시리얼 버퍼 크기 (보고된 값의 90%로 제한).";

            chkAggressiveBuffering.Content = "공격적 버퍼링";
            chkAggressiveBuffering.ToolTip = "더 부드러운 실행을 위해 컨트롤러에 둘 이상의 GCode 블록 버퍼링. grblHAL 전용!";
            chkKeepMdiFocus.Content = "MDI 포커스 유지";
            chkKeepMdiFocus.ToolTip = "더 부드러운 실행을 위해 컨트롤러에 둘 이상의 GCode 블록 버퍼링. grblHAL 전용!";
            chkFilterOk.Content = "\"ok\" 응답 필터링";
            chkFilterOk.ToolTip = "ok 응답이 콘솔 로깅을 압도할 때 활성화. 짧은 명령을 많이 보낼 때 주로 발생.";
            chkAutoCompress.Content = "변환 시 G코드 자동 압축";
            chkAutoCompress.ToolTip = "불필요한 G코드 명령 요소 제거.";
            chkRestoreWindowSize.Content = "시작 시 마지막 창 크기 복원";
            chkRestoreWindowSize.ToolTip = "다음 시작 시 창 크기 복원.";
            chkSendComments.Content = "주석 전송";
            chkSendComments.ToolTip = "전체 주석 전송.";
            chkAddLineNumbers.Content = "줄 번호 추가";
            chkAddLineNumbers.ToolTip = "컨트롤러가 줄 번호를 보고하도록 설정된 경우 줄 번호 추가.";
        }
    }
}
