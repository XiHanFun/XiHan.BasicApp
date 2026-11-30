// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization.Metadata;

namespace XiHan.BasicApp.Contracts.Events;

/// <summary>
/// 一个公开事件
/// </summary>
/// <remarks>
/// 插件可以订阅、随事件契约导出给插件开发者的事件：主题 <c>basicapp.&lt;包&gt;.&lt;事件&gt;</c>，CloudEvents 的 <c>type</c> 与主题相同，载荷按 <paramref name="Payload"/> 序列化
/// 界面上（Webhook 订阅选事件）显示 <paramref name="NameKey"/> 按调用方区域取的名称；只列出发出它的包登记过的（<see cref="PublicEventServiceCollectionExtensions.AddPublicEvent"/>），包关掉时不列，也就不取名字
/// </remarks>
/// <param name="Topic">主题</param>
/// <param name="Package">发出它的包（短名）</param>
/// <param name="NameKey">显示名的消息键：在发出它的包（<paramref name="Package"/>）的消息目录里</param>
/// <param name="Payload">载荷的序列化元数据：发出的包登记领域事件也用它，导出的 JSON Schema 与线上的形状一致</param>
/// <param name="Description">给插件开发者的说明（英文）</param>
public sealed record PublicEvent(string Topic, string Package, string NameKey, JsonTypeInfo Payload, string Description);
