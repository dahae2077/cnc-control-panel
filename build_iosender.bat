@echo off
cd /d C:\SynologyDrive\Work\ioSenderMod\ioSender
"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" ioSender.sln /p:Configuration=Debug /p:Platform="Any CPU"
