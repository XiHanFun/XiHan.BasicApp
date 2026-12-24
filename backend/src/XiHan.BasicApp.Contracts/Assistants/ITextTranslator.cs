// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Assistants;

/// <summary>
/// 文字翻译（AI 实现）
/// </summary>
/// <remarks>
/// 用的一方不引用 AI：AI 模块在 Feature 里登记实现，以 <c>IEnumerable&lt;ITextTranslator&gt;</c> 注入；AI 关掉时没有实现
/// 原文会发给缺省提供商的模型厂商，由用的一方决定哪些文字可以发出去
/// </remarks>
public interface ITextTranslator
{
    /// <summary>
    /// 译成指定语言
    /// </summary>
    /// <param name="text">原文</param>
    /// <param name="targetLanguage">目标语言，如 <c>zh-CN</c></param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>译文；没有缺省提供商、模型不可达或没给出文字即失败</returns>
    ValueTask<Result<string>> TranslateAsync(string text, string targetLanguage, CancellationToken cancellationToken);
}
