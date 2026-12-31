@echo off
chcp 65001 >nul
taskkill /IM JemmyWidget.exe /F >nul 2>&1
if %errorlevel%==0 (
    echo 已关闭捷咪小挂件。
) else (
    echo 捷咪小挂件当前未在运行。
)
timeout /t 2 >nul
