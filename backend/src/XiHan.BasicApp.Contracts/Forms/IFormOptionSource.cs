// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Forms;

/// <summary>
/// 表单字段的一种选项来源
/// </summary>
/// <remarks>
/// 模板里字段的「选项来源」写成 <c>种类</c> 或 <c>种类:参数</c>，如 <c>users</c>、<c>dict:gender</c>。Forms 自带字典、用户与部门三种，别的包实现本接口并登记到容器就多出一种，设计器与填表都不用改
/// 填表的人不需要额外权限：<c>form-options.list</c> 登录即可调用，实现只给出本侧任何登录的人都能看的内容，不带联系方式等个人信息
/// </remarks>
public interface IFormOptionSource
{
    /// <summary>
    /// 种类名，不含冒号且不与别的来源重复
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// 本侧能选用的来源
    /// </summary>
    /// <remarks>
    /// 设计器的下拉按它列出，发布模板时也按它核对，不在里面的不让发布
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>来源清单，这一侧用不了时为空</returns>
    Task<IReadOnlyList<FormOptionSourceInfo>> SourcesAsync(InvocationContext context);

    /// <summary>
    /// 能选的选项
    /// </summary>
    /// <remarks>
    /// 很多时可以只给一部分，填表的人输入关键字再查
    /// </remarks>
    /// <param name="argument">来源的参数，没有时为空串</param>
    /// <param name="keyword">关键字，为空即不筛</param>
    /// <param name="context">调用上下文</param>
    /// <returns>选项，不含停用的</returns>
    Task<IReadOnlyList<FormOption>> ListAsync(string argument, string? keyword, InvocationContext context);

    /// <summary>
    /// 按值找回选项
    /// </summary>
    /// <remarks>
    /// 给已经选过的值显示名称，并在提交时核对，所以停用的也要给出并标为停用
    /// </remarks>
    /// <param name="argument">来源的参数，没有时为空串</param>
    /// <param name="values">要找的值</param>
    /// <param name="context">调用上下文</param>
    /// <returns>找到的选项，来源里没有的值不在结果里</returns>
    Task<IReadOnlyList<FormOption>> FindAsync(string argument, IReadOnlyCollection<string> values, InvocationContext context);
}

/// <summary>
/// 一个能选用的来源
/// </summary>
/// <param name="Source">写进模板的来源名</param>
/// <param name="Name">显示名</param>
/// <param name="Group">所属的分组，不分组时为空</param>
public sealed record FormOptionSourceInfo(string Source, string Name, string? Group = null);

/// <summary>
/// 一个选项
/// </summary>
/// <param name="Value">选中后存进单据的值</param>
/// <param name="Label">名称</param>
/// <param name="Parent">上级选项的值，顶层为空</param>
/// <param name="Path">带上级的完整名称，与名称相同时为空</param>
/// <param name="Disabled">是否停用，停用的只显示、不能选</param>
public sealed record FormOption(string Value, string Label, string? Parent = null, string? Path = null, bool Disabled = false);
