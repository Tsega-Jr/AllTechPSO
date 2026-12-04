@echo off
rem ==============================================================================
rem XPay Docker Control Utility CLI for Windows (CMD / Batch)
rem Wrapper to execute xpay.ps1 with execution policy bypass
rem ==============================================================================

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0xpay.ps1" %*
exit /b %ERRORLEVEL%
