<#
.SYNOPSIS
    后端测试运行器：本机一次只跑一个测试项目里点名的测试类，不提供全量入口

.DESCRIPTION
    先构建点名的测试项目（连同它引用的包），再跑它
    架构测试可以整个项目跑；集成测试每个用例都起一次宿主、整个项目就是全量，必须用 -Class 或 -Method 写明跑哪几个
    不写项目名、写了几个项目都直接拒绝，一个测试进程也不起
    直接 dotnet test 整个解决方案或某个项目同样跑不起来：backend/test/Directory.Build.targets 只放行本脚本点名的那一个项目
    同时开几个本脚本，或写循环把所有测试类依次跑完，与全量是同一回事，不要这样绕开
    全部测试都过一遍由 CI 负责（.github/workflows/ci.yml）

.PARAMETER Project
    测试项目：Architecture 或 Integration，写全名 XiHan.BasicApp.Architecture.Tests 也认

.PARAMETER Class
    只跑这几个测试类：写类名，不写命名空间，多个用逗号隔开

.PARAMETER Method
    只跑这几个测试方法：写「类名.方法名」，多个用逗号隔开

.PARAMETER NoBuild
    不构建，直接跑上一次的产物（刚构建过时用）

.PARAMETER MaxThreads
    并行的测试线程数，缺省 4：留出足够的核给正在用这台机器的人

.PARAMETER List
    列出能跑的测试项目

.EXAMPLE
    pwsh -File backend/scripts/Test-Project.ps1 Integration -Class SettingsConfigsTests

.EXAMPLE
    pwsh -File backend/scripts/Test-Project.ps1 Architecture -NoBuild
#>
param(
    [Parameter(Position = 0)]
    [string]$Project,

    [string[]]$Class,

    [string[]]$Method,

    [switch]$NoBuild,

    [int]$MaxThreads = 4,

    [switch]$List,

    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Rest
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$prefix = 'XiHan.BasicApp.'
$suffix = '.Tests'
$testRoot = Join-Path (Split-Path -Parent $PSScriptRoot) 'test'

# 整个项目就是全量的测试项目：必须写明测试类或方法
$classOnly = @('XiHan.BasicApp.Integration.Tests')

# 测试项目 = test 下名字以 .Tests 结尾、有同名项目文件的目录
$all = @(Get-ChildItem $testRoot -Directory |
    Where-Object { $_.Name.EndsWith($suffix, [StringComparison]::Ordinal) -and (Test-Path (Join-Path $_.FullName "$($_.Name).csproj")) } |
    ForEach-Object { $_.Name } |
    Sort-Object)

# 说明为什么不跑、该怎么写，以退出码 2 结束
function Deny-Run([string]$Reason) {
    [Console]::Error.WriteLine("[test] ✗ $Reason")
    [Console]::Error.WriteLine('  测试必须分开跑，一次一个项目：pwsh -File backend/scripts/Test-Project.ps1 Architecture，或 Integration -Class <类名>[,<类名>]，跑完一个再跑下一个')
    exit 2
}

# 列表与报错里都用短名：去掉公共前缀与 .Tests 后缀
if ($List) {
    $all | ForEach-Object { $_.Substring($prefix.Length, $_.Length - $prefix.Length - $suffix.Length) }
    exit 0
}

# pwsh -File 不拆逗号：「A,B」会当成一个字符串传进来，这里拆开再数个数
$named = @(@($Project) + @($Rest) | Where-Object { $_ } | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if ($named.Count -eq 0) { Deny-Run '没写跑哪个测试项目，全量测试已禁用' }
if ($named.Count -gt 1) { Deny-Run "一次只能跑一个测试项目，收到 $($named.Count) 个：$($named -join ' ')" }

# 短名、包名与测试项目名归到同一个写法
$name = $named[0]
if (-not $name.StartsWith($prefix, [StringComparison]::Ordinal)) { $name = $prefix + $name }
if (-not $name.EndsWith($suffix, [StringComparison]::Ordinal)) { $name += $suffix }
if ($name -cnotin $all) { Deny-Run "没有这个测试项目：$($named[0])" }

# 过滤器只收确切的名字：通配符能一次挑出一大批
$filters = @()
foreach ($filter in @(@{ Option = '--filter-class'; Names = $Class }, @{ Option = '--filter-method'; Names = $Method })) {
    $names = @($filter.Names | Where-Object { $_ } | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
    if ($names.Count -eq 0) { continue }
    $wild = @($names | Where-Object { $_.Contains('*') })
    if ($wild.Count -gt 0) { Deny-Run "过滤器不收通配符：$($wild -join ' ')" }
    # 类名前面的命名空间由 xUnit 的通配符补上
    $filters += $filter.Option
    $filters += @($names | ForEach-Object { "*.$_" })
}
if ($filters.Count -eq 0 -and $name -cin $classOnly) { Deny-Run "$name 整个项目就是全量，要用 -Class 写明跑哪几个测试类" }

$path = Join-Path $testRoot "$name/$name.csproj"
if (-not $NoBuild) {
    & dotnet build $path -c Release
    if ($LASTEXITCODE -ne 0) {
        [Console]::Error.WriteLine('[test] ✗ 构建失败，没有跑测试')
        exit $LASTEXITCODE
    }
}

$scope = if ($filters.Count -gt 0) { "：$($filters -join ' ')" } else { '' }
Write-Host "[test] 只跑 $name，测试线程上限 $MaxThreads$scope"

# test/Directory.Build.targets 只放行这个变量点名的项目；跑完还原，不留在调用方的会话里
$previous = $env:XIHAN_SINGLE_TEST_PROJECT
$env:XIHAN_SINGLE_TEST_PROJECT = $name
try {
    & dotnet test --project $path -c Release --no-build -- --max-threads $MaxThreads @filters
    $code = $LASTEXITCODE
}
finally {
    $env:XIHAN_SINGLE_TEST_PROJECT = $previous
}

exit $code
