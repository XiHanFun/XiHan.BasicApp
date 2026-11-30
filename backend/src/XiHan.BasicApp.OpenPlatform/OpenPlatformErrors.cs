// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.OpenPlatform;

/// <summary>
/// 开放平台包的错误码
/// </summary>
/// <remarks>
/// 格式为 <c>OPENPLATFORM_&lt;KIND&gt;_&lt;NNN&gt;</c>
/// </remarks>
public static class OpenPlatformErrors
{
    /// <summary>
    /// 缺少签名请求头
    /// </summary>
    /// <remarks>
    /// 参数 <c>headers</c>（缺的头）
    /// </remarks>
    public const string SignatureHeadersMissing = "OPENPLATFORM_DENIED_001";

    /// <summary>
    /// 时间戳超出时间窗
    /// </summary>
    /// <remarks>
    /// 参数 <c>seconds</c>（允许的偏差秒数）
    /// </remarks>
    public const string TimestampExpired = "OPENPLATFORM_DENIED_002";

    /// <summary>
    /// AppKey 不存在、凭证停用或归属人账号不正常
    /// </summary>
    public const string AccessKeyInvalid = "OPENPLATFORM_DENIED_003";

    /// <summary>
    /// 客户端地址不在凭证归属人设定的 IP 白名单内
    /// </summary>
    /// <remarks>
    /// 参数 <c>ip</c>
    /// </remarks>
    public const string IpNotAllowed = "OPENPLATFORM_DENIED_004";

    /// <summary>
    /// 缺少内容签名（<c>X-Content-Sign</c>，GET 也要带空串的散列）
    /// </summary>
    public const string ContentSignMissing = "OPENPLATFORM_DENIED_005";

    /// <summary>
    /// 内容签名与请求体明文的散列不符
    /// </summary>
    public const string ContentSignMismatch = "OPENPLATFORM_DENIED_006";

    /// <summary>
    /// 请求签名不符
    /// </summary>
    public const string SignatureMismatch = "OPENPLATFORM_DENIED_007";

    /// <summary>
    /// <c>X-Timestamp</c> 不是 Unix 秒
    /// </summary>
    public const string TimestampInvalid = "OPENPLATFORM_VALIDATION_001";

    /// <summary>
    /// <c>X-Nonce</c> 太长（最多 128 个字符）
    /// </summary>
    public const string NonceInvalid = "OPENPLATFORM_VALIDATION_002";

    /// <summary>
    /// <c>X-Sign-Algorithm</c> 与凭证归属人设定的算法不一致
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>、<c>expected</c>
    /// </remarks>
    public const string SignAlgorithmMismatch = "OPENPLATFORM_VALIDATION_003";

    /// <summary>
    /// 内容签名算法不认识
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string ContentAlgorithmUnsupported = "OPENPLATFORM_VALIDATION_004";

    /// <summary>
    /// 加密算法不认识
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string EncryptAlgorithmUnsupported = "OPENPLATFORM_VALIDATION_005";

    /// <summary>
    /// 请求体超过上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>（字节）
    /// </remarks>
    public const string BodyTooLarge = "OPENPLATFORM_VALIDATION_006";

    /// <summary>
    /// 加密的请求体解不开（格式不对、IV 不对或密钥不符）
    /// </summary>
    public const string BodyDecryptFailed = "OPENPLATFORM_VALIDATION_007";

    /// <summary>
    /// 随机串在时间窗内已经用过（重放）
    /// </summary>
    public const string NonceReplayed = "OPENPLATFORM_CONFLICT_001";

    /// <summary>
    /// OAuth 应用不存在
    /// </summary>
    /// <remarks>
    /// 我的应用里也指别人的与平台的。参数 <c>id</c>
    /// </remarks>
    public const string OAuthAppNotFound = "OPENPLATFORM_NOTFOUND_001";

    /// <summary>
    /// ClientId 已被占用（全局唯一）
    /// </summary>
    /// <remarks>
    /// 参数 <c>clientId</c>
    /// </remarks>
    public const string ClientIdTaken = "OPENPLATFORM_CONFLICT_002";

    /// <summary>
    /// 公开客户端没有密钥，不能重置
    /// </summary>
    public const string PublicClientHasNoSecret = "OPENPLATFORM_CONFLICT_003";

    /// <summary>
    /// ClientId 格式不对
    /// </summary>
    /// <remarks>
    /// 须是 3 到 100 位字母、数字、<c>. _ -</c>。参数 <c>value</c>
    /// </remarks>
    public const string ClientIdInvalid = "OPENPLATFORM_VALIDATION_008";

    /// <summary>
    /// 授权类型不支持
    /// </summary>
    /// <remarks>
    /// 须含 <c>authorization_code</c>，可加 <c>refresh_token</c>。参数 <c>value</c>
    /// </remarks>
    public const string GrantTypeUnsupported = "OPENPLATFORM_VALIDATION_009";

    /// <summary>
    /// 授权范围不支持
    /// </summary>
    /// <remarks>
    /// 须含 <c>openid</c>，可加 <c>profile email phone</c>。参数 <c>value</c>
    /// </remarks>
    public const string ScopeUnsupported = "OPENPLATFORM_VALIDATION_010";

    /// <summary>
    /// 回调地址不对
    /// </summary>
    /// <remarks>
    /// 须是 1 到 10 条绝对地址、不带片段，http 只限本机。参数 <c>value</c>
    /// </remarks>
    public const string RedirectUriInvalid = "OPENPLATFORM_VALIDATION_011";

    /// <summary>
    /// 主页或 Logo 不是 http / https 地址
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string UrlInvalid = "OPENPLATFORM_VALIDATION_012";

    /// <summary>
    /// 没有授权过这个应用
    /// </summary>
    /// <remarks>
    /// 参数 <c>clientId</c>
    /// </remarks>
    public const string ConsentNotFound = "OPENPLATFORM_NOTFOUND_002";

    /// <summary>
    /// 授权请求不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>error</c>（OAuth 错误码）、<c>description</c>
    /// </remarks>
    public const string AuthorizeRequestInvalid = "OPENPLATFORM_VALIDATION_014";

    /// <summary>
    /// 开放接口凭证的缺省额度参数写错了
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string ApiRateLimitConfigInvalid = "OPENPLATFORM_VALIDATION_015";

    /// <summary>
    /// 不支持的筛选或排序
    /// </summary>
    /// <remarks>
    /// 消息用 <c>FilterUnsupported</c> 或 <c>SortUnsupported</c>
    /// </remarks>
    public const string QueryUnsupported = "OPENPLATFORM_VALIDATION_013";

    /// <summary>
    /// 签名密钥不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string SigningKeyNotFound = "OPENPLATFORM_NOTFOUND_003";

    /// <summary>
    /// 已有一把待接替的签名密钥，不能再轮换
    /// </summary>
    /// <remarks>
    /// 参数 <c>keyId</c>（待接替的那把）
    /// </remarks>
    public const string SigningKeyRotationPending = "OPENPLATFORM_CONFLICT_004";

    /// <summary>
    /// 正在签名的密钥不能停用
    /// </summary>
    /// <remarks>
    /// 参数 <c>keyId</c>
    /// </remarks>
    public const string SigningKeyInUse = "OPENPLATFORM_CONFLICT_005";

    /// <summary>
    /// 入站报文不存在（或已过保留期删掉）
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>（只进详情，文案不带）
    /// </remarks>
    public const string InboundWebhookNotFound = "OPENPLATFORM_NOTFOUND_004";

    /// <summary>
    /// 保留天数的参数值不合法
    /// </summary>
    /// <remarks>
    /// 入站报文与 Webhook 投递记录的保留天数都须是 1 到 3650 的整数，文案按参数区分。参数 <c>value</c>
    /// </remarks>
    public const string RetentionInvalid = "OPENPLATFORM_VALIDATION_016";

    /// <summary>
    /// Webhook 推送地址不对
    /// </summary>
    /// <remarks>
    /// 须是 http / https 的绝对地址、不带用户信息与片段，最长 2000 个字符。参数 <c>value</c>
    /// </remarks>
    public const string WebhookUrlInvalid = "OPENPLATFORM_VALIDATION_017";

    /// <summary>
    /// Webhook 推送地址落在出站策略不允许的网段
    /// </summary>
    /// <remarks>
    /// 回环、内网、云元数据等地址，除非在出站策略里放行。参数 <c>host</c>
    /// </remarks>
    public const string WebhookAddressDenied = "OPENPLATFORM_VALIDATION_018";

    /// <summary>
    /// 不是可订阅的事件类型
    /// </summary>
    /// <remarks>
    /// 须是 Contracts 公开事件的主题，订阅至少选一个。参数 <c>value</c>
    /// </remarks>
    public const string WebhookEventTypeUnsupported = "OPENPLATFORM_VALIDATION_019";

    /// <summary>
    /// Webhook 订阅指定的所属账号不可用
    /// </summary>
    /// <remarks>
    /// 管理员指定的所属账号须是本侧在用的账号：别的侧的、停用的、删除的都不行。参数 <c>id</c>（只进详情，文案不带）
    /// </remarks>
    public const string WebhookOwnerInvalid = "OPENPLATFORM_VALIDATION_020";

    /// <summary>
    /// Webhook 订阅不存在
    /// </summary>
    /// <remarks>
    /// 别的侧的、个人中心里别人的也是。参数 <c>id</c>（只进详情，文案不带）
    /// </remarks>
    public const string WebhookSubscriptionNotFound = "OPENPLATFORM_NOTFOUND_005";

    /// <summary>
    /// Webhook 投递不存在
    /// </summary>
    /// <remarks>
    /// 别的侧的也是。参数 <c>id</c>（只进详情，文案不带）
    /// </remarks>
    public const string WebhookDeliveryNotFound = "OPENPLATFORM_NOTFOUND_006";

    /// <summary>
    /// 投递还在等待，不能重推
    /// </summary>
    public const string WebhookDeliveryPending = "OPENPLATFORM_CONFLICT_006";

    /// <summary>
    /// 订阅没有启用，不能重推
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string WebhookSubscriptionNotEnabled = "OPENPLATFORM_CONFLICT_007";
}
