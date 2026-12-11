# 发布脚本：升版本 -> 提交 -> 打 tag -> push GitHub -> npm publish -> 校验
# 用法（PowerShell，在仓库任意处执行）：
#   $env:NPM_TOKEN='npm_xxx'; pwsh -File scripts/release.ps1 -Bump patch
#   或： pwsh -File scripts/release.ps1 -Bump minor -NpmToken npm_xxx
# 常用开关：
#   -Bump patch|minor|major|none   版本号怎么升（none=不改）
#   -SkipPush                       只本地提交/发布 npm，不推 GitHub
#   -SkipNpm                        只提交/推 GitHub，不发 npm
# 说明：
#   * 令牌只用于本次发布，写到临时文件、发完即删；不会进仓库。
#   * GitHub push 若网络不通会报错，重试即可。
#   * 市场（dsh-plugin.org）无需操作：仓库有 topic dsh-plugin + README 收录声明，会自动扫描更新。
param(
  [ValidateSet('patch','minor','major','none')][string]$Bump = 'patch',
  [string]$NpmToken = $env:NPM_TOKEN,
  [switch]$SkipNpm,
  [switch]$SkipPush
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo
$git = 'C:\Program Files\Git\cmd\git.exe'; if (-not (Test-Path $git)) { $git = 'git' }
$npm = (Get-Command npm.cmd -ErrorAction SilentlyContinue).Source; if (-not $npm) { $npm = 'C:\nvm4w\nodejs\npm.cmd' }
$cache = Join-Path $repo '.npm-cache'

# 1) 升版本号（不自动提交/tag）
if ($Bump -ne 'none') {
  & $npm version $Bump --no-git-tag-version --cache $cache | Out-Null
}
$pkg = Get-Content (Join-Path $repo 'package.json') -Raw | ConvertFrom-Json
$ver = $pkg.version
$name = $pkg.name
Write-Host "==> 发布 $name@$ver"

# 2) 提交 + tag
& $git add -A
& $git -c user.name='dsh-session-board' -c user.email='noreply@example.com' commit -m "release: v$ver" 2>$null
& $git tag -f "v$ver" | Out-Null

# 3) push GitHub
if (-not $SkipPush) {
  Write-Host '==> git push main / tag'
  & $git push origin main
  & $git push -f origin "v$ver"
}

# 4) npm 发布（令牌临时、发完删除）
if (-not $SkipNpm) {
  if (-not $NpmToken) { throw '缺少 npm 令牌：用 -NpmToken 或先设 $env:NPM_TOKEN' }
  $tmp = Join-Path $env:TEMP ("npmrc-" + [guid]::NewGuid().ToString('N') + ".tmp")
  "registry=https://registry.npmjs.org/`n//registry.npmjs.org/:_authToken=$NpmToken`n" | Set-Content $tmp -Encoding ascii
  try {
    Write-Host '==> npm whoami'
    & $npm whoami --userconfig $tmp --cache $cache
    Write-Host '==> npm publish'
    & $npm publish --access public --userconfig $tmp --cache $cache --registry https://registry.npmjs.org
    Write-Host '==> 校验（可能有几分钟传播延迟）'
    & $npm view $name version --cache $cache --registry https://registry.npmjs.org
  }
  finally {
    Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    Write-Host '==> 已删除临时 npmrc'
  }
}

Write-Host "==> 完成：$name@$ver"
