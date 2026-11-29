// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime.Languages;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证附加语言包
/// </summary>
/// <remarks>
/// 本工程嵌入了一份 hi-IN 语言包样本（<c>LanguagePack/basicapp.files/hi-IN.json</c>，只翻了一个键）：登记后与内置目录合并，
/// 写进启用的区域即可被协商到；翻了的键出 hi-IN，没翻的沿回退链落到 en-US
/// </remarks>
public sealed class LanguagePackTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void AnAssemblyWithoutLanguagePackResources_IsRejected()
        => Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddLanguagePack(typeof(string)));

    [Fact]
    public async Task AnAdditionalLanguage_TranslatesWhatItHas_AndFallsBackToEnglishForTheRest()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: static builder =>
        {
            builder.Services.AddLanguagePack(typeof(LanguagePackTests));
            builder.Configuration.AddInMemoryCollection([new("XiHan:Localization:Locales", "en-US,zh-CN,zh-TW,ja-JP,ko-KR,de-DE,es-ES,fr-FR,pt-BR,ru-RU,hi-IN")]);
        });
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var token = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var id = Guid.NewGuid();

        var (translated, translatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/import-tasks/{id}", token: token, acceptLanguage: "hi-IN"));
        Assert.Equal(HttpStatusCode.NotFound, translated.StatusCode);
        Assert.Equal("hi-IN", translated.Content.Headers.ContentLanguage.Single());
        Assert.Equal($"आयात कार्य {id} मौजूद नहीं है।", translatedBody.GetProperty("detail").GetString());

        var (fallback, fallbackBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/export-tasks/{id}", token: token, acceptLanguage: "hi-IN"));
        Assert.Equal(HttpStatusCode.NotFound, fallback.StatusCode);
        Assert.Equal($"Export task {id} does not exist.", fallbackBody.GetProperty("detail").GetString());
    }
}
