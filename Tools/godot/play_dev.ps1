# Gets the latest code from GitHub, builds it and starts the dev game (or the editor with "editor").
# The update is skipped, and your local version runs, when you have uncommitted edits, unpushed commits,
# are on another branch, or are offline. So local changes are never touched.
param([string]$Mode = "")

$godot = "C:\Users\smitt\Projects\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$root = Resolve-Path "$PSScriptRoot\..\.."
$project = Join-Path $root "godot"

function Update-FromGitHub {
	Set-Location $root
	$branch = git rev-parse --abbrev-ref HEAD
	if ($branch -ne "main") { Write-Host "On branch '$branch', not updating." -ForegroundColor Yellow; return $true }

	Write-Host "Checking GitHub for updates..."
	git fetch --quiet origin main 2>$null
	if ($LASTEXITCODE -ne 0) { Write-Host "Couldn't reach GitHub, running your current version." -ForegroundColor Yellow; return $true }

	$behind = [int](git rev-list --count HEAD..origin/main)
	$ahead = [int](git rev-list --count origin/main..HEAD)
	# Real local work only: Godot rewrites .import files with other line endings on every import, which is not a change.
	$dirty = git diff HEAD --ignore-cr-at-eol --name-only
	if ($behind -eq 0) { Write-Host "Already up to date."; return $true }
	if (-not $dirty) { git checkout -- . 2>$null }   # only line-ending noise: put it back so the pull can go ahead

	if ($dirty -or $ahead -gt 0) {
		Write-Host ""
		Write-Host "GitHub has $behind new commit(s), but you have local changes, so NOT updating." -ForegroundColor Yellow
		Write-Host "Running your local version. Commit and pull (or push) when you're ready to merge." -ForegroundColor Yellow
		Start-Sleep -Seconds 4
		return $true
	}

	git merge --ff-only --quiet origin/main
	if ($LASTEXITCODE -ne 0) { Write-Host "Update failed, running your current version." -ForegroundColor Yellow; return $true }
	Write-Host "Updated: pulled $behind new commit(s)." -ForegroundColor Green
	git log --oneline -n ([Math]::Min($behind, 5)) | ForEach-Object { Write-Host "  $_" }
	return $true
}

Update-FromGitHub | Out-Null

# Every run, not just after a pull: a model or sound that was never imported shows up missing in game.
# Fast when nothing is new.
Write-Host "Importing any new assets..."
& ($godot -replace '\.exe$', '_console.exe') --headless --path "$project" --import *> $null
Set-Location $root
if (-not (git diff HEAD --ignore-cr-at-eol --name-only)) { git checkout -- . 2>$null }   # importing rewrites line endings only

Write-Host "Building..."
dotnet build "$project\RiskOfCopyright.csproj" -nologo -v q
if ($LASTEXITCODE -ne 0) {
	Write-Host ""
	Write-Host "Build failed. See the errors above." -ForegroundColor Red
	Read-Host "Press Enter to close"
	exit 1
}

# The .NET garbage collector panics (collects over and over) once the machine is 90% full; let it wait to 98% (hex 62).
$env:DOTNET_GCHighMemPercent = "62"
if ($Mode -eq "editor") { Start-Process $godot -ArgumentList "--path", "`"$project`"", "--editor" }
else { Start-Process $godot -ArgumentList "--path", "`"$project`"" }
