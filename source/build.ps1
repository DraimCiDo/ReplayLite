$ErrorActionPreference = 'Stop'
$OutputEncoding = [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$appRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$toolRoot = Join-Path $appRoot '.deps-cache'
New-Item -ItemType Directory -Path $toolRoot -Force | Out-Null
$versionText = [IO.File]::ReadAllText((Join-Path $appRoot 'VERSION')).Trim()
if ($versionText -notmatch '^\d+\.\d+\.\d+$') { throw 'VERSION must use MAJOR.MINOR.PATCH format' }
$assemblyInfo = @"
using System.Reflection;
[assembly: AssemblyTitle("ReplayLite")]
[assembly: AssemblyProduct("ReplayLite")]
[assembly: AssemblyDescription("Windows replay buffer with NVIDIA NVENC")]
[assembly: AssemblyVersion("$versionText.0")]
[assembly: AssemblyFileVersion("$versionText.0")]
"@
[IO.File]::WriteAllText((Join-Path $toolRoot 'AssemblyInfo.cs'), $assemblyInfo, [Text.UTF8Encoding]::new($false))
$wpf = Join-Path (Split-Path -Parent $compiler) 'WPF'
& $compiler /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 "/out:$toolRoot\LucideTool.exe" /r:System.dll /r:System.Core.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.Xaml.dll "/r:$wpf\WindowsBase.dll" "/r:$wpf\PresentationCore.dll" "$PSScriptRoot\LucideTool.cs"
if ($LASTEXITCODE -ne 0) { throw 'Lucide build compiler failed' }
& "$toolRoot\LucideTool.exe" "$appRoot\assets\lucide" "$appRoot\assets\marks" "$toolRoot\lucide-atlas.png"
if ($LASTEXITCODE -ne 0) { throw 'Lucide SVG rasterization failed' }
& $compiler /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 "/out:$toolRoot\IconTool.exe" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "/resource:$toolRoot\lucide-atlas.png,ReplayLite.Lucide.png" "$PSScriptRoot\LucideAssets.cs" "$PSScriptRoot\Ui.cs" "$PSScriptRoot\IconTool.cs"
if ($LASTEXITCODE -ne 0) { throw "Icon compiler exit code: $LASTEXITCODE" }
& "$toolRoot\IconTool.exe" "$appRoot\assets"
if ($LASTEXITCODE -ne 0) { throw "Icon export exit code: $LASTEXITCODE" }
& $compiler /nologo /target:winexe /main:ReplayLite.Program /platform:x64 /optimize+ /codepage:65001 /warn:4 "/win32manifest:$PSScriptRoot\app.manifest" "/win32icon:$appRoot\assets\ReplayLite.ico" "/out:$appRoot\ReplayLite.exe" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/r:$appRoot\NAudio.dll" "/resource:$toolRoot\lucide-atlas.png,ReplayLite.Lucide.png" "$PSScriptRoot\LucideAssets.cs" "$PSScriptRoot\ReplayLite.cs" "$PSScriptRoot\CaptureRecovery.cs" "$PSScriptRoot\CaptureRecoveryTests.cs" "$PSScriptRoot\Audio.cs" "$PSScriptRoot\AudioRecoveryTests.cs" "$PSScriptRoot\SelfTest.cs" "$PSScriptRoot\Ui.cs" "$PSScriptRoot\MainForm.cs" "$PSScriptRoot\LibraryUi.cs" "$PSScriptRoot\LibraryTests.cs" "$PSScriptRoot\ClipLibrary.cs" "$PSScriptRoot\ClipPlayer.cs" "$PSScriptRoot\ClipEditor.cs" "$PSScriptRoot\ClipIndex.cs" "$PSScriptRoot\Games.cs" "$PSScriptRoot\GameUi.cs" "$PSScriptRoot\GameWindows.cs" "$PSScriptRoot\AppAudio.cs" "$PSScriptRoot\Encoding.cs" "$PSScriptRoot\Remote.cs" "$PSScriptRoot\ExtraUi.cs" "$PSScriptRoot\ExtraTests.cs" "$PSScriptRoot\HomeUi.cs" "$PSScriptRoot\Highlights.cs" "$PSScriptRoot\HighlightTests.cs" "$PSScriptRoot\HighlightConfig.cs" "$PSScriptRoot\FeatureTests.cs" "$PSScriptRoot\ShellIntegration.cs" "$PSScriptRoot\UiRefreshTests.cs" "$PSScriptRoot\Locale.cs" "$PSScriptRoot\LocalizedUi.cs" "/resource:$PSScriptRoot\Localization.tsv,ReplayLite.Localization.tsv" "$PSScriptRoot\Branding.cs" "$PSScriptRoot\WindowMotion.cs" "$PSScriptRoot\LanguageUi.cs" "$PSScriptRoot\WindowTheme.cs" "$PSScriptRoot\AdvancedSettings.cs" "$PSScriptRoot\Preferences.cs" "$PSScriptRoot\PreferencesTests.cs" "$PSScriptRoot\AdvancedSettingsTests.cs" "$PSScriptRoot\InputControls.cs" "$PSScriptRoot\Monitors.cs" "$PSScriptRoot\Updates.cs" "$PSScriptRoot\Deployment.cs" "$PSScriptRoot\Startup.cs" "$toolRoot\AssemblyInfo.cs"
if ($LASTEXITCODE -ne 0) { throw "Compiler exit code: $LASTEXITCODE" }
Write-Output 'Build passed: ReplayLite.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$appRoot\UpdateHelper.exe" "$PSScriptRoot\Locale.cs" "/resource:$PSScriptRoot\Localization.tsv,ReplayLite.Localization.tsv" /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "$PSScriptRoot\Deployment.cs" "$PSScriptRoot\UpdateHelper.cs" "$toolRoot\AssemblyInfo.cs"
if ($LASTEXITCODE -ne 0) { throw 'Update helper build failed' }
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/win32manifest:$PSScriptRoot\app.manifest" "/win32icon:$appRoot\assets\ReplayLite.ico" "/out:$appRoot\Uninstall.exe" "$PSScriptRoot\Locale.cs" "/resource:$PSScriptRoot\Localization.tsv,ReplayLite.Localization.tsv" /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "$PSScriptRoot\Deployment.cs" "$PSScriptRoot\Startup.cs" "$PSScriptRoot\HighlightConfig.cs" "$PSScriptRoot\Uninstall.cs" "$toolRoot\AssemblyInfo.cs"
if ($LASTEXITCODE -ne 0) { throw 'Uninstaller build failed' }
