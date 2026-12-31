Set fso = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
baseDir = fso.GetParentFolderName(WScript.ScriptFullName)
exePath = fso.BuildPath(baseDir, "dist\JemmyWidget.exe")
If fso.FileExists(exePath) Then
    shell.CurrentDirectory = fso.BuildPath(baseDir, "dist")
    shell.Run """" & exePath & """", 1, False
Else
    MsgBox "找不到挂件程序：" & exePath & vbCrLf & "请先运行 重新编译.bat", vbExclamation, "捷咪小挂件"
End If
