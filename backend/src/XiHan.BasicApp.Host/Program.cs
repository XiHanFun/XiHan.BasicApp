// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Host;
using XiHan.BasicApp.Host.Commands;
using XiHan.BasicApp.Host.Contracts;
using XiHan.Framework.Hosting.CommandLine;

// plugins keygen / sign：插件发布者的签名工具，只读写本机文件，不构建宿主
if (PluginPackageCommand.Matches(args))
{
    return await PluginPackageCommand.RunAsync(args, Console.Out, Console.Error, CancellationToken.None);
}

// contracts export：构建宿主、导出接口文档，不启动应用、不连数据库
if (ContractsExporter.TryParse(args, out var outputDirectory))
{
    using var exportApp = BasicAppHost.Create(args);
    return ContractsExporter.Export(exportApp, outputDirectory);
}

// 命令模式：同一套装配，不监听端口；命令经完整内核管道，日志只写 stderr，stdout 只承载命令输出
if (CommandLineMode.IsCommand(args))
{
    var commandApp = BasicAppHost.Create(args, CommandLineMode.Configure);
    return SchemaCommand.IsBeforeStart(args)
        ? await SchemaCommand.RunBeforeStartAsync(args, commandApp.Services, Console.Out, Console.Error, CancellationToken.None)
        : await commandApp.RunXiHanCommandLineAsync(args);
}

await using var app = BasicAppHost.Create(args);
if (!await SchemaStartup.UpgradeAsync(app))
{
    return 1;
}

// 起不来（如端口被占用）即以失败退出，不留一个不干活的进程
if (!await HostStartup.StartAsync(app))
{
    return 1;
}

// 种子要求应用处于服务状态：先启动，再按配置执行
if (!await SeedStartup.RunAsync(app))
{
    await app.StopAsync();
    return 1;
}

await app.WaitForShutdownAsync();
return 0;
