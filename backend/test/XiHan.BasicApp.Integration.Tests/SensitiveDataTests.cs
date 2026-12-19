// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Runtime.Http;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证报文里敏感值的打码
/// </summary>
/// <remarks>
/// JSON 按字段名打码：单个值整个换掉，数组逐项换（套着的数组也换），对象与数组里的对象按里面的字段名判；没有可打码的原文返回，不重新排版
/// </remarks>
public sealed class SensitiveDataTests
{
    [Theory]
    [InlineData("""{"tokens":["a","b"]}""", """{"tokens":["***","***"]}""")]
    [InlineData("""{"secrets":[["a"],1,null,true]}""", """{"secrets":[["***"],"***","***","***"]}""")]
    [InlineData("""{"credentials":[{"user":"ann","password":"p"}]}""", """{"credentials":[{"user":"ann","password":"***"}]}""")]
    [InlineData("""{"token":{"value":"v","secret":"s"},"names":["a"]}""", """{"token":{"value":"v","secret":"***"},"names":["a"]}""")]
    [InlineData("""[{"api_key":"k"}]""", """[{"api_key":"***"}]""")]
    public void JsonBodies_MaskSensitiveNames_IncludingEveryArrayItem(string body, string expected)
        => Assert.Equal(expected, SensitiveData.MaskBody(body, "application/json"));

    [Theory]
    [InlineData("""{ "names": ["a", "b"], "tokens": [] }""", "application/json")]
    [InlineData("""{"tokens":["a"]""", "application/json")]
    [InlineData("""{"tokens":["a"]}""", "text/plain")]
    public void BodiesWithNothingToMask_StayAsTheyAre(string body, string mediaType)
        => Assert.Equal(body, SensitiveData.MaskBody(body, mediaType));
}
