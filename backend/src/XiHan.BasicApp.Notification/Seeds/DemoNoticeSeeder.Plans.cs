// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Runtime.Seeding;

namespace XiHan.BasicApp.Notification.Seeds;

/// <summary>
/// 一条演示通知
/// </summary>
/// <remarks>
/// 时间都是距此刻的天数：创建、发布（空即草稿）、生效与到期（负数在过去）、删除（撤回）；
/// 目标按编码或登录名引用名册；<see cref="Receipts"/> 指定个别收件人的阅读状态，其余按发布距今的时长分布
/// </remarks>
/// <param name="Title">标题（一侧之内唯一，是首写的业务键）</param>
/// <param name="Type">类型</param>
/// <param name="Priority">优先级</param>
/// <param name="Target">定向方式</param>
/// <param name="Author">作者的登录名</param>
/// <param name="CreatedDaysAgo">创建距今的天数</param>
internal sealed record NoticePlan(string Title, NotificationType Type, NotificationPriority Priority, NotificationTargetType Target, string Author, double CreatedDaysAgo)
{
    /// <summary>
    /// 正文
    /// </summary>
    public string Content { get; init; } = string.Empty;

    /// <summary>
    /// 正文格式
    /// </summary>
    public NotificationContentFormat Format { get; init; } = NotificationContentFormat.Text;

    /// <summary>
    /// 目标：角色编码、部门编码或登录名
    /// </summary>
    public IReadOnlyList<string> Targets { get; init; } = [];

    /// <summary>
    /// 发布距今的天数，空即草稿
    /// </summary>
    public double? PublishedDaysAgo { get; init; }

    /// <summary>
    /// 生效时间距今的天数
    /// </summary>
    public double? StartsInDays { get; init; }

    /// <summary>
    /// 到期时间距今的天数，负数即已过期
    /// </summary>
    public double? ExpiresInDays { get; init; }

    /// <summary>
    /// 删除（撤回）距今的天数
    /// </summary>
    public double? DeletedDaysAgo { get; init; }

    /// <summary>
    /// 是否需要确认
    /// </summary>
    public bool NeedConfirm { get; init; }

    /// <summary>
    /// 是否必读
    /// </summary>
    public bool Mandatory { get; init; }

    /// <summary>
    /// 是否顶部横幅
    /// </summary>
    public bool Banner { get; init; }

    /// <summary>
    /// 是否登录弹窗
    /// </summary>
    public bool Popup { get; init; }

    /// <summary>
    /// 投递渠道
    /// </summary>
    public MessageChannels Channels { get; init; } = MessageChannels.InApp;

    /// <summary>
    /// 图标
    /// </summary>
    public string? Icon { get; init; }

    /// <summary>
    /// 跳转链接
    /// </summary>
    public string? Link { get; init; }

    /// <summary>
    /// 备注
    /// </summary>
    public string? Remark { get; init; }

    /// <summary>
    /// 个别收件人的阅读状态
    /// </summary>
    public IReadOnlyList<(string UserName, DemoReceipt Receipt)> Receipts { get; init; } = [];
}

/// <summary>
/// 各侧的演示通知清单
/// </summary>
public sealed partial class DemoNoticeSeeder
{
    private const string Admin = DemoRoster.AdminUserName;

    private const string SuperAdmin = SeedOptions.SuperAdminUserName;

    private static readonly NoticePlan[] _platformPlans =
    [
        new("平台例行维护：本周六 02:00–04:00 暂停服务", NotificationType.System, NotificationPriority.High, NotificationTargetType.All, SuperAdmin, 1.7)
        {
            Content = "届时登录、开放接口与 Webhook 投递会短暂中断，排队中的邮件与短信在恢复后继续发送。请提前安排好租户侧的批量操作。",
            PublishedDaysAgo = 1.6, ExpiresInDays = 4.5, Banner = true, Icon = "lucide:wrench",
            Receipts = [(SuperAdmin, DemoReceipt.Unread)],
        },
        new("运维与审计账号须在本月底前开启双因素认证", NotificationType.Security, NotificationPriority.Urgent, NotificationTargetType.Role, SuperAdmin, 6.4)
        {
            Content = "为满足等保要求，运维与审计角色的账号须在本月底前到「个人中心 › 安全设置」开启双因素认证，逾期未开启的账号将被限制敏感操作。",
            Targets = ["operator", "observer"], PublishedDaysAgo = 6.2, NeedConfirm = true, Mandatory = true, Popup = true, Icon = "lucide:shield-check", Link = "/profile",
        },
        new("retail 租户欠费停用的后续处理", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.User, SuperAdmin, 9.4)
        {
            Content = "连锁零售集团（retail）因欠费已暂停服务。客户经理正在跟进续费，期间请勿删除其数据；如客户来电，请引导联系商务。",
            Targets = ["platform.ops", "platform.support"], PublishedDaysAgo = 9.3, Icon = "lucide:store",
        },
        new("【待办】复核本周新开通租户的资料", NotificationType.Todo, NotificationPriority.Normal, NotificationTargetType.User, "platform.ops", 0.9)
        {
            Content = "本周新开通 3 个租户，请核对营业执照、联系人与套餐是否一致，复核完成后点「确认」。",
            Targets = [SuperAdmin, "platform.ops", "platform.audit"], PublishedDaysAgo = 0.8, NeedConfirm = true, Icon = "lucide:clipboard-check", Link = "/tenancy/tenants",
            Receipts = [(SuperAdmin, DemoReceipt.Read), ("platform.ops", DemoReceipt.Unread)],
        },
        new("紧急：对象存储访问异常，文件上传暂不可用", NotificationType.Emergency, NotificationPriority.Urgent, NotificationTargetType.All, "platform.ops", 21.1)
        {
            Content = "对象存储所在机房网络抖动，文件上传与预览暂不可用，已切换备用线路处理中。已恢复，本通知已过期。",
            PublishedDaysAgo = 21.0, ExpiresInDays = -20.6, Banner = true, Channels = MessageChannels.InApp | MessageChannels.Email, Icon = "lucide:triangle-alert",
        },
        new("平台审计月报（11 月）已出", NotificationType.Business, NotificationPriority.Low, NotificationTargetType.Role, SuperAdmin, 10.6)
        {
            Content = "11 月的登录、权限变更与开放接口调用审计月报已生成，可在「审计日志」按月份筛选查看。",
            Targets = ["observer"], PublishedDaysAgo = 10.5, Icon = "lucide:file-chart-column",
        },
        new("运维值班表（12 月）", NotificationType.Todo, NotificationPriority.Normal, NotificationTargetType.Role, SuperAdmin, 3.3)
        {
            Content = "12 月值班表已排好：工作日 platform.ops、周末 platform.support 轮值，有冲突请在本周内提出。",
            Targets = ["operator"], PublishedDaysAgo = 3.2, NeedConfirm = true, Icon = "lucide:calendar-clock",
        },
        new("新租户开通审批规范", NotificationType.System, NotificationPriority.Normal, NotificationTargetType.All, SuperAdmin, 14.6)
        {
            Content = "即日起，企业版租户开通须经商务与运维双人复核；独立数据库的租户先初始化数据库，再开通管理员。",
            PublishedDaysAgo = 14.5, NeedConfirm = true, Icon = "lucide:file-check",
            Receipts = [(SuperAdmin, DemoReceipt.Confirmed)],
        },
        new("数据库例行巡检窗口", NotificationType.System, NotificationPriority.Normal, NotificationTargetType.All, "platform.ops", 0.4)
        {
            Content = "后天凌晨 01:00–02:00 进行数据库例行巡检，期间报表导出可能变慢。本通知到生效时间才出现在收件箱。",
            PublishedDaysAgo = 0.3, StartsInDays = 2, ExpiresInDays = 3, Icon = "lucide:database",
        },
        new("下季度产品路线图预告", NotificationType.System, NotificationPriority.Low, NotificationTargetType.All, SuperAdmin, 2.5)
        {
            Content = "## 下季度计划\n\n- 工作流：并行网关与会签\n- 报表：大屏模板市场\n- 开放平台：Webhook 重放\n\n> 草稿，待评审后发布。",
            Format = NotificationContentFormat.Markdown, Icon = "lucide:map",
        },
        new("春节值班安排", NotificationType.Todo, NotificationPriority.Normal, NotificationTargetType.Role, SuperAdmin, 1.2)
        {
            Content = "春节期间按 7×24 值班，请在下周前提交可值班的日期。",
            Targets = ["operator"], NeedConfirm = true, StartsInDays = 30, Icon = "lucide:calendar-heart",
        },
        new("平台维护时间调整（误发）", NotificationType.System, NotificationPriority.Normal, NotificationTargetType.All, "platform.ops", 12.2)
        {
            Content = "维护时间写错了，已撤回重发。",
            PublishedDaysAgo = 12.1, DeletedDaysAgo = 12.0,
        },
    ];

    private static readonly NoticePlan[] _demoPlans =
    [
        new("关于调整冬季考勤打卡时间的通知", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.All, "hr", 25.0)
        {
            Content = "自下周一起，冬季上班打卡时间调整为 9:00，下班 17:30；弹性打卡窗口保持 30 分钟。请知悉并确认。",
            PublishedDaysAgo = 24.5, NeedConfirm = true, Channels = MessageChannels.InApp | MessageChannels.Email, Icon = "lucide:clock",
            Receipts = [(Admin, DemoReceipt.Confirmed), ("lead", DemoReceipt.Confirmed)],
        },
        new("系统升级公告：12 月 20 日晚间停机维护", NotificationType.System, NotificationPriority.High, NotificationTargetType.All, Admin, 2.8)
        {
            Content = "12 月 20 日 22:00–24:00 系统升级，期间无法登录。请提前保存正在编辑的表单与流程。",
            PublishedDaysAgo = 2.6, ExpiresInDays = 9, Banner = true, Channels = MessageChannels.InApp | MessageChannels.Bot, Icon = "lucide:server-cog",
            Receipts = [(Admin, DemoReceipt.Unread), ("manager", DemoReceipt.Unread), ("hr", DemoReceipt.Read)],
        },
        new("信息安全承诺书签署（职能与业务部门）", NotificationType.Security, NotificationPriority.High, NotificationTargetType.Department, Admin, 8.0)
        {
            Content = "## 信息安全承诺\n\n1. 不在外部网盘存放客户资料；\n2. 离开工位锁屏；\n3. 发现异常登录立即上报。\n\n研发中心与产品部已在上月签署，本次面向职能与业务部门。阅读后请点击「确认」完成签署。",
            Format = NotificationContentFormat.Markdown, Targets = ["mkt", "sales", "hr", "fin", "ops"], PublishedDaysAgo = 7.8, NeedConfirm = true, Mandatory = true, Popup = true,
            Channels = MessageChannels.InApp | MessageChannels.Email, Icon = "lucide:file-lock",
        },
        new("年终述职与绩效面谈安排", NotificationType.Todo, NotificationPriority.High, NotificationTargetType.Role, "hr", 4.9)
        {
            Content = "请各部门负责人在 12 月 25 日前完成本部门的述职材料汇总，并预约与下属的一对一绩效面谈。",
            Targets = [DemoRoster.DepartmentManagerRole], PublishedDaysAgo = 4.7, NeedConfirm = true, Icon = "lucide:presentation",
            Receipts = [(Admin, DemoReceipt.Read), ("manager", DemoReceipt.Confirmed)],
        },
        new("研发中心代码评审规范（第二版）", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.Department, "manager", 6.3)
        {
            Content = "合并请求须至少一名同组成员与一名跨组成员评审；涉及数据库结构的改动须附升级脚本说明。",
            Targets = ["rd"], PublishedDaysAgo = 6.1, NeedConfirm = true, Icon = "lucide:git-pull-request",
            Receipts = [("manager", DemoReceipt.Confirmed), ("lead", DemoReceipt.Read)],
        },
        new("前端组技术分享：组件库主题定制实践", NotificationType.Business, NotificationPriority.Low, NotificationTargetType.Department, "manager", 2.0)
        {
            Content = "本周五 16:00 三楼小会议室，张伟分享组件库主题令牌与暗色模式的落地经验，欢迎旁听。",
            Targets = ["rd-fe"], PublishedDaysAgo = 1.9, Icon = "lucide:palette",
        },
        new("销售部第四季度冲刺目标确认", NotificationType.Todo, NotificationPriority.High, NotificationTargetType.Role, Admin, 4.0)
        {
            Content = "第四季度剩余目标已拆分到个人，请在 CRM 中核对自己的指标并点击确认。",
            Targets = [DemoRoster.SalesRole], PublishedDaysAgo = 3.9, NeedConfirm = true, Icon = "lucide:target",
        },
        new("紧急：机房空调故障，暂停非必要发布", NotificationType.Emergency, NotificationPriority.Urgent, NotificationTargetType.Department, Admin, 16.3)
        {
            Content = "机房空调故障，温度持续升高。研发与运维暂停一切非必要发布，等待恢复通知。已恢复，本通知已过期。",
            Targets = ["rd", "ops"], PublishedDaysAgo = 16.2, ExpiresInDays = -15.8, Banner = true, Channels = MessageChannels.InApp | MessageChannels.Sms, Icon = "lucide:thermometer",
        },
        new("异地登录提醒：请确认是否本人操作", NotificationType.Security, NotificationPriority.Urgent, NotificationTargetType.User, Admin, 0.95)
        {
            Content = "系统检测到你的账号在新的城市登录。如果不是本人操作，请立即修改密码并到「个人中心 › 登录设备」下线陌生设备。",
            Targets = ["lead", "sunhao", "wuting"], PublishedDaysAgo = 0.9, NeedConfirm = true, Popup = true, Icon = "lucide:map-pin", Link = "/profile",
            Receipts = [("sunhao", DemoReceipt.Unread), ("wuting", DemoReceipt.Read)],
        },
        new("新员工入职引导：请完善个人资料", NotificationType.System, NotificationPriority.Normal, NotificationTargetType.User, "hr", 18.5)
        {
            Content = "欢迎加入！请在「个人中心」上传头像、填写紧急联系人，并阅读员工手册。",
            Targets = ["zhaolei", "fengyu", "lina"], PublishedDaysAgo = 18.4, Icon = "lucide:user-round-plus", Link = "/profile",
        },
        new("市场部年会活动预算审批结果", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.Department, Admin, 9.3)
        {
            Content = "年会活动预算已审批通过，额度 18 万元，请按预算明细执行并在活动结束后一周内报销。",
            Targets = ["mkt"], PublishedDaysAgo = 9.2, Icon = "lucide:badge-check",
        },
        new("国庆节放假安排", NotificationType.Business, NotificationPriority.Low, NotificationTargetType.All, "hr", 75.0)
        {
            Content = "10 月 1 日至 7 日放假调休，共 7 天。假期已结束，本通知已过期。",
            PublishedDaysAgo = 74.0, ExpiresInDays = -66.0, Icon = "lucide:flag",
        },
        new("财务系统切换演练", NotificationType.Todo, NotificationPriority.Normal, NotificationTargetType.Role, Admin, 0.6)
        {
            Content = "后天上午进行财务系统切换演练，演练期间请勿录入正式凭证。本通知到生效时间才出现在收件箱。",
            Targets = [DemoRoster.FinanceRole], PublishedDaysAgo = 0.5, StartsInDays = 1.5, ExpiresInDays = 8, NeedConfirm = true, Icon = "lucide:calculator",
        },
        new("台风预警：明日全员居家办公", NotificationType.Emergency, NotificationPriority.Urgent, NotificationTargetType.All, Admin, 27.4)
        {
            Content = "气象台发布台风红色预警，明日全员居家办公，请保持通讯畅通。台风已过境，本通知已过期。",
            PublishedDaysAgo = 27.3, ExpiresInDays = -26.6, Banner = true, Popup = true, Channels = MessageChannels.InApp | MessageChannels.Sms, Icon = "lucide:cloud-lightning",
        },
        new("年假余额核对", NotificationType.Todo, NotificationPriority.Low, NotificationTargetType.Role, "hr", 11.7)
        {
            Content = "请在「工作台 › 我的假期」核对今年剩余年假，有误请在月底前联系人力资源部。",
            Targets = [DemoRoster.EmployeeRole], PublishedDaysAgo = 11.6, NeedConfirm = true, Icon = "lucide:calendar-check",
            Receipts = [("hr", DemoReceipt.Confirmed), ("lead", DemoReceipt.Unread)],
        },
        new("办公网络 Wi-Fi 密码更新", NotificationType.System, NotificationPriority.Normal, NotificationTargetType.All, Admin, 5.4)
        {
            Content = "办公区 Wi-Fi 密码已更新，新密码张贴在各楼层前台，访客网络不变。",
            PublishedDaysAgo = 5.3, Icon = "lucide:wifi",
            Receipts = [(Admin, DemoReceipt.Read), ("lead", DemoReceipt.Read)],
        },
        new("第四季度优秀员工评选结果公示", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.All, "hr", 1.4)
        {
            Content = "经部门推荐与评审，第四季度优秀员工为：王芳、孙浩、唐敏、余航。公示期 3 天，如有异议请联系人力资源部。",
            PublishedDaysAgo = 1.3, Icon = "lucide:award",
            Receipts = [(Admin, DemoReceipt.Unread), ("hr", DemoReceipt.Read), ("lead", DemoReceipt.Unread)],
        },
        new("2027 年春节放假安排（草稿）", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.All, "hr", 1.1)
        {
            Content = "放假时间待国务院办公厅通知发布后确认。",
            Icon = "lucide:calendar-days",
        },
        new("季度安全演练方案", NotificationType.Security, NotificationPriority.High, NotificationTargetType.Role, Admin, 3.4)
        {
            Content = "下季度开展一次钓鱼邮件演练与一次账号泄露应急演练，方案待审计员会签。",
            Targets = [DemoRoster.AuditorRole], NeedConfirm = true, Icon = "lucide:shield-alert",
        },
        new("产品需求评审会：会员体系改版", NotificationType.Todo, NotificationPriority.Normal, NotificationTargetType.Department, "manager", 0.6)
        {
            Content = "下周三 10:00 评审会员体系改版需求，请产品部提前在需求池补齐原型链接。",
            Targets = ["product"], StartsInDays = 3, Icon = "lucide:list-checks",
        },
        new("生产事故应急响应流程（待审）", NotificationType.Emergency, NotificationPriority.Urgent, NotificationTargetType.User, Admin, 5.6)
        {
            Content = "# 生产事故应急响应\n\n1. 值班人 5 分钟内响应；\n2. 30 分钟内同步影响范围；\n3. 恢复后 48 小时内提交复盘。",
            Format = NotificationContentFormat.Markdown, Targets = [Admin, "jiangbo"], Mandatory = true, Icon = "lucide:siren",
        },
        new("研发部周会改期（误发）", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.Department, "manager", 7.4)
        {
            Content = "日期写错了，已撤回。",
            Targets = ["rd"], PublishedDaysAgo = 7.3, DeletedDaysAgo = 7.2,
        },
    ];

    private static readonly NoticePlan[] _sampleTechPlans =
    [
        new("欢迎使用示例科技工作台", NotificationType.System, NotificationPriority.Normal, NotificationTargetType.All, Admin, 20.2)
        {
            Content = "工作台已开通，可以在「组织」维护成员，在「消息中心」查看公告。",
            PublishedDaysAgo = 20.0, Popup = true, Icon = "lucide:party-popper",
        },
        new("本月报销截止：25 日", NotificationType.Todo, NotificationPriority.Normal, NotificationTargetType.All, Admin, 3.1)
        {
            Content = "本月报销单请在 25 日前提交，逾期顺延到下月。",
            PublishedDaysAgo = 3.0, NeedConfirm = true, Icon = "lucide:receipt",
            Receipts = [(Admin, DemoReceipt.Read)],
        },
        new("客户资料保密规定", NotificationType.Security, NotificationPriority.High, NotificationTargetType.All, Admin, 9.2)
        {
            Content = "客户资料只能在工作台内查看与导出，禁止通过个人邮箱或即时通讯工具外传。阅读后请确认。",
            PublishedDaysAgo = 9.0, NeedConfirm = true, Mandatory = true, Icon = "lucide:lock",
        },
        new("团建活动报名", NotificationType.Business, NotificationPriority.Low, NotificationTargetType.All, Admin, 0.8)
        {
            Content = "月底团建初定周边徒步，报名表稍后发布。",
            Icon = "lucide:mountain",
        },
        new("系统切换通知", NotificationType.System, NotificationPriority.Normal, NotificationTargetType.All, Admin, 35.5)
        {
            Content = "旧版 OA 已下线，数据已迁到新工作台。本通知已过期。",
            PublishedDaysAgo = 35.0, ExpiresInDays = -30.0, Icon = "lucide:repeat",
        },
    ];

    private static readonly NoticePlan[] _startupPlans =
    [
        new("工作室例会改到周四", NotificationType.Business, NotificationPriority.Normal, NotificationTargetType.All, Admin, 2.1)
        {
            Content = "本周起例会改到周四 10:00，线上会议链接不变。",
            PublishedDaysAgo = 2.0, Icon = "lucide:users",
        },
        new("免费版额度说明", NotificationType.System, NotificationPriority.Low, NotificationTargetType.All, Admin, 0.7)
        {
            Content = "免费版最多 5 个成员席位、1 GB 存储，超出后请升级套餐。",
            Icon = "lucide:info",
        },
    ];

    private static readonly NoticePlan[] _trialPlans =
    [
        new("试用期使用指南", NotificationType.System, NotificationPriority.High, NotificationTargetType.All, Admin, 6.2)
        {
            Content = "试用期内可体验基础版的全部功能，到期前可在「租户信息」申请续费或升级。",
            PublishedDaysAgo = 6.0, Icon = "lucide:compass",
        },
    ];
}
