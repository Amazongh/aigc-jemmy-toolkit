@echo off
chcp 65001 >nul
taskkill /IM JemmyWidget.exe /F >nul 2>&1
dotnet build "%~dp0src\JemmyWidget.csproj" -c Release -o "%~dp0dist" --nologo
if %errorlevel%==0 (
    echo 编译成功！正在启动捷咪小挂件...
    wscript.exe "%~dp0启动捷咪小挂件.vbs"
) else (
    echo 编译失败，请检查错误信息。
    pause
)
