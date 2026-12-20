// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using SqlFunc = SqlSugar.SqlFunc;

namespace XiHan.BasicApp.Files.Seeds;

/// <summary>
/// 一条演示存储配置
/// </summary>
/// <param name="Code">编码</param>
/// <param name="Name">名称</param>
/// <param name="Type">存储类型</param>
/// <param name="Endpoint">服务地址（本地存储为空）</param>
/// <param name="Region">区域</param>
/// <param name="Bucket">桶</param>
/// <param name="Active">是否启用</param>
/// <param name="Order">排序</param>
/// <param name="Remark">备注</param>
/// <param name="ConditionalWrites">是否条件写入</param>
internal sealed record DemoStorageConfig(string Code, string Name, StorageType Type, string? Endpoint, string? Region, string Bucket, bool Active, int Order, string Remark, bool ConditionalWrites = true);

/// <summary>
/// 一份演示文件
/// </summary>
/// <param name="Name">原始文件名（同一侧按它判断写没写过）</param>
/// <param name="Uploader">上传人的登录名</param>
/// <param name="DaysAgo">上传距今的天数</param>
/// <param name="Content">内容</param>
/// <param name="Tags">标签</param>
/// <param name="Access">访问级别</param>
/// <param name="Remark">备注</param>
/// <param name="Status">状态；已损坏的主副本记为校验失败，另有一份正常的副本可切换</param>
/// <param name="Downloads">下载次数</param>
/// <param name="ExpiresInDays">临时文件距到期的天数，空即不是临时文件</param>
/// <param name="SharesContentOf">秒传：与这一侧哪份文件内容相同</param>
/// <param name="CopyTo">再复制一份到哪条存储配置（编码）</param>
/// <param name="CopyDisabled">复制出的副本是否停用</param>
internal sealed record DemoLibraryFile(
    string Name,
    string Uploader,
    double DaysAgo,
    Func<CancellationToken, Task<byte[]>> Content,
    string? Tags,
    FileAccessLevel Access,
    string? Remark = null,
    FileStatus Status = FileStatus.Normal,
    int Downloads = 0,
    int? ExpiresInDays = null,
    string? SharesContentOf = null,
    string? CopyTo = null,
    bool CopyDisabled = false);

/// <summary>
/// 文件库与存储配置的演示种子
/// </summary>
/// <remarks>
/// 号段 900 + 30 + 5，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，排在演示租户、组织与角色之后：
/// 存储配置：平台与 <c>demo</c> 各一条启用的本地归档存储（放副本），再各几条停用的 S3、MinIO、OSS、COS 占位配置（密钥是占位值，停用即不建实例、不连接）
/// 文件：平台、<c>demo</c> 与 <c>sample-tech</c> 三侧，经 <see cref="FileService"/> 写进本地存储，能预览与下载；上传人是名册里的人，
/// 覆盖图片、文档、表格、压缩包、音频与其他类型，三种访问级别、正常、已归档与已损坏、临时文件、秒传共用对象与多副本；上传时间往前推到最近 30 天内
/// 运营数据只首写：配置按所属侧与编码、文件按侧与原始文件名（都含已删除的），写过就不碰、删掉的不补
/// 每一侧经 <see cref="ITenantScopeRunner"/> 另起一次调用写入；上传人找不到（运营删了账号）即跳过那一份
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
public sealed class DemoFilesSeeder(ITenantScopeRunner runner, SeedOptions options) : ISeeder
{
    /// <summary>
    /// 平台一侧的本地归档存储
    /// </summary>
    public const string PlatformArchive = "local-archive";

    /// <summary>
    /// 演示租户的本地归档存储
    /// </summary>
    public const string DemoArchive = "demo-archive";

    /// <summary>
    /// S3 兼容占位配置的访问密钥 ID
    /// </summary>
    public const string PlaceholderKeyId = "demo-placeholder-key";

    /// <summary>
    /// S3 兼容占位配置的访问密钥
    /// </summary>
    public const string PlaceholderSecret = "demo-placeholder-secret";

    private const string SampleTech = "sample-tech";

    /// <inheritdoc />
    public string Name => "files.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 3) + 5;

    /// <summary>
    /// 各侧的存储配置
    /// </summary>
    internal static IReadOnlyDictionary<string, IReadOnlyList<DemoStorageConfig>> StorageConfigs { get; } = new Dictionary<string, IReadOnlyList<DemoStorageConfig>>(StringComparer.Ordinal)
    {
        [TenantIds.Platform] =
        [
            new(PlatformArchive, "本地归档存储", StorageType.Local, null, null, "archive", true, 20, "演示数据：放文件的第二份副本，与缺省本地存储同一个根目录"),
            new("minio-backup", "MinIO 备份", StorageType.MinIO, "http://minio.example.internal:9000", null, "xihan-backup", false, 30, "演示数据：占位配置，密钥是占位值，未启用即不连接"),
            new("aliyun-oss", "阿里云 OSS（杭州）", StorageType.Oss, "https://oss-cn-hangzhou.aliyuncs.com", "cn-hangzhou", "xihan-assets", false, 40, "演示数据：占位配置，密钥是占位值，未启用即不连接"),
            new("tencent-cos", "腾讯云 COS（广州）", StorageType.Cos, "https://cos.ap-guangzhou.myqcloud.com", "ap-guangzhou", "xihan-media", false, 50, "演示数据：占位配置，服务不认条件写入所以关掉，未启用即不连接", ConditionalWrites: false),
            new("aws-s3", "Amazon S3（香港）", StorageType.S3, "https://s3.ap-east-1.amazonaws.com", "ap-east-1", "xihan-archive", false, 60, "演示数据：占位配置，密钥是占位值，未启用即不连接"),
        ],
        [DemoRoster.TenantId] =
        [
            new(DemoArchive, "本租户归档存储", StorageType.Local, null, null, DemoArchive, true, 10, "演示数据：本租户自己的本地存储，放重要文件的第二份副本"),
            new("demo-oss", "阿里云 OSS（本租户）", StorageType.Oss, "https://oss-cn-shanghai.aliyuncs.com", "cn-shanghai", "demo-tenant-files", false, 20, "演示数据：占位配置，密钥是占位值，未启用即不连接"),
            new("demo-minio", "自建 MinIO", StorageType.MinIO, "http://minio.demo.example.internal:9000", null, "demo-files", false, 30, "演示数据：占位配置，密钥是占位值，未启用即不连接"),
            new("demo-cos", "腾讯云 COS（本租户）", StorageType.Cos, "https://cos.ap-shanghai.myqcloud.com", "ap-shanghai", "demo-media", false, 40, "演示数据：占位配置，服务不认条件写入所以关掉，未启用即不连接", ConditionalWrites: false),
        ],
    };

    /// <summary>
    /// 各侧的文件，按上传先后
    /// </summary>
    internal static IReadOnlyDictionary<string, IReadOnlyList<DemoLibraryFile>> Files { get; } = new Dictionary<string, IReadOnlyList<DemoLibraryFile>>(StringComparer.Ordinal)
    {
        [TenantIds.Platform] =
        [
            new("XiHan 品牌标识.png", SeedOptions.SuperAdminUserName, 29.8, Png(128, 128, 0x1D4ED8, (24, 24, 80, 80, 0xFFFFFF), (40, 40, 48, 48, 0x1D4ED8)), "品牌", FileAccessLevel.Public, "公开：登录页与邮件模板引用", Downloads: 126),
            new("品牌素材包.zip", SeedOptions.SuperAdminUserName, 29.5, Zip(("README.txt", "XiHan 品牌素材：标识、配色与字体说明。"), ("colors.json", "{\"primary\":\"#1D4ED8\",\"accent\":\"#F59E0B\"}")), "品牌", FileAccessLevel.Authenticated, Downloads: 18, CopyTo: PlatformArchive),
            new("外包交付物-门户改版.zip", "platform.dev", 28.2, Zip(("CHANGES.md", "# 门户改版交付\n\n- 首页布局\n- 帮助中心入口\n")), "外包", FileAccessLevel.Authorized, "外包合同已结束，归档留存", FileStatus.Archived, Downloads: 4),
            new("平台运维手册.pdf", "platform.ops", 27.1, Pdf("XiHan Platform Operations Handbook", "1. Daily checks: health endpoint, disk usage, backup jobs.", "2. Tenant provisioning: create tenant, assign edition, invite admin.", "3. Incident response: page on-call, record timeline, write review."), "运维,手册", FileAccessLevel.Authenticated, Downloads: 37),
            new("安全审计报告 2026Q3.pdf", "platform.audit", 24.3, Pdf("Security Audit Report 2026 Q3", "Scope: platform accounts, tenant isolation, access policies.", "Findings: 0 critical, 2 medium, 5 low.", "All medium findings have been fixed and verified."), "审计", FileAccessLevel.Authorized, "上季度报告，已归档", FileStatus.Archived, Downloads: 9),
            new("租户开通流程.md", "platform.support", 20.6, Text("# 租户开通流程\n\n1. 确认客户的套餐与到期时间\n2. 在「租户」页面开通，选择共享库或独立库\n3. 填写管理员邮箱，系统发送初始密码\n4. 回访客户，确认能正常登录\n"), "租户,流程", FileAccessLevel.Authenticated, Downloads: 15),
            new("告警提示音.wav", "platform.ops", 15.4, _ => Task.FromResult(DemoFileContents.Wav(880, 600)), "运维", FileAccessLevel.Authenticated, Downloads: 3),
            new("套餐价目表 2027.xlsx", SeedOptions.SuperAdminUserName, 12.2, Sheet(["套餐", "席位上限", "存储（GB）", "年费（元）"], ["免费版", "5", "1", "0"], ["基础版", "50", "20", "6800"], ["专业版", "200", "100", "19800"], ["企业版", "不限", "1000", "面议"]), "套餐,价格", FileAccessLevel.Authorized, Downloads: 21),
            new("客户支持话术.md", "platform.support", 6.3, Text("# 客户支持话术\n\n## 忘记密码\n\n请在登录页点击「忘记密码」，按邮件提示重置。\n\n## 席位不足\n\n请联系管理员在「租户」页面申请扩容，或升级套餐。\n"), "支持", FileAccessLevel.Authenticated, Downloads: 8),
            new("平台巡检报告-12 月.csv", "platform.ops", 3.1, Csv(["日期", "检查项", "结果", "备注"], ["2026-12-01", "数据库备份", "正常", string.Empty], ["2026-12-02", "磁盘用量", "告警", "日志盘 82%"], ["2026-12-03", "证书有效期", "正常", "剩余 210 天"]), "运维,巡检", FileAccessLevel.Authorized, Downloads: 2),
        ],
        [DemoRoster.TenantId] =
        [
            new("公司 Logo.png", DemoRoster.AdminUserName, 29.9, Png(120, 120, 0x0F766E, (20, 20, 80, 80, 0xFFFFFF), (35, 35, 50, 50, 0x0F766E), (52, 52, 16, 16, 0xF59E0B)), "品牌", FileAccessLevel.Public, "公开：邮件签名与对外文档引用", Downloads: 64),
            new("外包合同（已到期）.pdf", "duwei", 29.6, Pdf("Outsourcing Agreement (expired)", "Party A: XiHan Demo Co.", "Party B: Legacy IT Services Ltd.", "Term: 2025-01-01 to 2026-06-30"), "合同", FileAccessLevel.Authorized, "合同已到期，顾问已离场，归档留存", FileStatus.Archived, Downloads: 6),
            new("2025 年度总结.pdf", DemoRoster.AdminUserName, 29.1, Pdf("Annual Review 2025", "Revenue grew 32% year over year.", "Headcount: 33 across 13 departments.", "Focus for 2026: product quality and customer success."), "总结", FileAccessLevel.Authenticated, "去年的总结，已归档", FileStatus.Archived, Downloads: 41),
            new("员工手册（2026 版）.pdf", "hr", 28.4, Pdf("Employee Handbook 2026", "Chapter 1: Working hours and attendance.", "Chapter 2: Leave policy (annual, sick, personal).", "Chapter 3: Expense claims and travel.", "Chapter 4: Information security."), "制度,人事", FileAccessLevel.Authenticated, Downloads: 46, CopyTo: DemoArchive),
            new("离职交接清单-林雪.md", "yangqing", 27.2, Text("# 离职交接清单：林雪（华南大区）\n\n- [x] 客户资料移交郭强\n- [x] 归还笔记本电脑与门禁卡\n- [x] 账号停用\n"), "人事", FileAccessLevel.Authorized, Downloads: 3),
            new("考勤与休假制度.md", "yangqing", 26.5, Text("# 考勤与休假制度\n\n## 工作时间\n\n周一至周五 9:00–18:00，午休一小时。\n\n## 年假\n\n入职满一年 5 天，每满一年加 1 天，最多 15 天。\n\n## 请假流程\n\n在「发起中心」提交请假申请，超过 3 天需人事部审批。\n"), "制度,人事", FileAccessLevel.Authenticated, Downloads: 31, CopyTo: DemoArchive),
            new("2026 年度预算表.xlsx", "denghui", 25.3, Sheet(["部门", "人力成本（万元）", "差旅（万元）", "采购（万元）", "合计（万元）"], ["研发中心", "620", "18", "85", "723"], ["产品部", "96", "6", "4", "106"], ["市场部", "180", "42", "60", "282"], ["销售部", "210", "75", "12", "297"], ["人力资源部", "64", "5", "8", "77"]), "财务,预算", FileAccessLevel.Authorized, Downloads: 12),
            new("固件升级包 v2.3.1.bin", "jiangbo", 23.4, _ => Task.FromResult(DemoFileContents.Binary(2048, 231)), "运维", FileAccessLevel.Authorized, "门禁控制器固件，刷机前先核对型号", Downloads: 5),
            new("销售合同模板.pdf", "songtao", 21.2, Pdf("Sales Contract Template", "1. Products and quantities: see Appendix A.", "2. Price and payment: 30% prepayment, 70% on delivery.", "3. Delivery: within 15 working days after prepayment."), "合同,销售", FileAccessLevel.Authorized, Downloads: 22),
            new("服务器清单.csv", "jiangbo", 19.4, Csv(["主机名", "用途", "地址", "配置", "负责人"], ["app-01", "应用", "10.20.1.11", "8C16G", "余航"], ["app-02", "应用", "10.20.1.12", "8C16G", "余航"], ["db-01", "数据库主", "10.20.2.21", "16C64G", "蒋波"], ["db-02", "数据库从", "10.20.2.22", "16C64G", "蒋波"]), "运维,资产", FileAccessLevel.Authorized, Downloads: 11, CopyTo: DemoArchive, CopyDisabled: true),
            new("产品路线图 2027.pdf", "huangli", 18.2, Pdf("Product Roadmap 2027", "Q1: workflow designer v2, report screens.", "Q2: mobile approvals, offline forms.", "Q3: AI assistant for data analysis.", "Q4: marketplace for plugins."), "产品,规划", FileAccessLevel.Authorized, Downloads: 19),
            new("客户来电录音-示例.wav", "hanbing", 16.3, _ => Task.FromResult(DemoFileContents.Wav(440, 900)), "销售,录音", FileAccessLevel.Authorized, "示例录音：仅一段提示音", Downloads: 2),
            new("供应商付款明细.csv", "pengfei", 15.2, Csv(["付款日期", "供应商", "金额（元）", "状态"], ["2026-11-05", "华东办公用品", "12800.00", "已付"], ["2026-11-12", "云服务商", "36500.00", "已付"], ["2026-11-20", "物业公司", "8800.00", "已付"]), "财务", FileAccessLevel.Authorized, "11 月已对账，归档", FileStatus.Archived, Downloads: 2),
            new("市场活动海报.png", "maxiaoyu", 14.1, Png(180, 240, 0xF59E0B, (0, 0, 180, 60, 0xB45309), (20, 90, 140, 20, 0xFFFFFF), (20, 120, 100, 12, 0xFFFFFF), (20, 190, 140, 30, 0x1E3A8A)), "市场,海报", FileAccessLevel.Authenticated, Downloads: 27),
            new("Q4 销售目标分解.xlsx", "tangmin", 13.3, Sheet(["销售", "10 月（万元）", "11 月（万元）", "12 月（万元）"], ["宋涛", "120", "130", "150"], ["唐敏", "60", "65", "80"], ["韩冰", "55", "60", "70"], ["冯宇", "20", "30", "40"]), "销售", FileAccessLevel.Authorized, Downloads: 8),
            new("首页改版设计稿.png", "lina", 12.4, Png(240, 150, 0xF8FAFC, (0, 0, 240, 24, 0x1D4ED8), (0, 24, 48, 126, 0xE2E8F0), (60, 36, 168, 40, 0xFFFFFF), (60, 86, 80, 52, 0xFFFFFF), (148, 86, 80, 52, 0xFFFFFF)), "设计稿,前端", FileAccessLevel.Authorized, Downloads: 14, CopyTo: DemoArchive),
            new("接口文档-订单服务.json", "sunhao", 11.2, Text("{\n  \"service\": \"orders\",\n  \"operations\": [\n    { \"id\": \"orders.list\", \"method\": \"POST\", \"path\": \"/api/orders:list\" },\n    { \"id\": \"orders.create\", \"method\": \"POST\", \"path\": \"/api/orders\" }\n  ]\n}\n"), "后端,接口", FileAccessLevel.Authorized, Downloads: 6),
            new("华东区客户拜访记录.xlsx", "luoqian", 10.3, Sheet(["日期", "客户", "联系人", "结论"], ["2026-11-28", "华东制造", "王总", "下月签约"], ["2026-12-01", "沪上物流", "李经理", "需要方案演示"], ["2026-12-03", "江南零售", "陈主任", "预算待批"]), "市场,客户", FileAccessLevel.Authorized, Downloads: 4),
            new("数据库变更脚本 v6.zip", "liuyang", 9.4, Zip(("001_orders.sql", "ALTER TABLE orders ADD COLUMN remark VARCHAR(500) NULL;"), ("002_index.sql", "CREATE INDEX ix_orders_created_at ON orders (created_at);")), "后端,发布", FileAccessLevel.Authorized, Downloads: 7),
            new("员工手册.pdf", "zhangwei", 9.1, Pdf("Employee Handbook 2026"), "制度", FileAccessLevel.Authenticated, "秒传：与人事上传的员工手册内容相同", Downloads: 3, SharesContentOf: "员工手册（2026 版）.pdf"),
            new("11 月报销汇总.xlsx", "xiaoyan", 8.2, Sheet(["报销人", "部门", "类别", "金额（元）"], ["王建国", "研发中心", "差旅", "3260.00"], ["何军", "华东大区", "招待", "1880.00"], ["宋涛", "销售部", "差旅", "5420.00"], ["余航", "运维部", "办公", "320.00"]), "财务,报销", FileAccessLevel.Authorized, Downloads: 5),
            new("需求评审纪要-1203.md", "zhengkai", 7.3, Text("# 需求评审纪要（12 月 3 日）\n\n参会：黄丽、王建国、张伟、刘洋、陈静\n\n## 结论\n\n1. 报表大屏下周进入开发\n2. 移动端审批排到 Q1\n"), "产品,会议纪要", FileAccessLevel.Authenticated, Downloads: 10),
            new("回归测试报告-第 48 周.pdf", "chenjing", 6.2, Pdf("Regression Test Report - Week 48", "Cases: 412 run, 405 passed, 7 failed.", "Blockers: none. Majors: 2 (fixed in build 1.4.0-rc.2).", "Recommendation: ready for release."), "测试,周报", FileAccessLevel.Authenticated, Downloads: 9),
            new("组件库配色方案.png", "lina", 5.2, Png(200, 80, 0xFFFFFF, (0, 0, 40, 80, 0x1D4ED8), (40, 0, 40, 80, 0x0F766E), (80, 0, 40, 80, 0xF59E0B), (120, 0, 40, 80, 0xDC2626), (160, 0, 40, 80, 0x475569)), "设计稿", FileAccessLevel.Authenticated, Downloads: 6),
            new("缺陷统计.csv", "xuming", 4.1, Csv(["模块", "严重", "一般", "轻微"], ["报表", "0", "3", "5"], ["流程", "1", "2", "4"], ["文件", "0", "1", "2"]), "测试", FileAccessLevel.Authenticated, Downloads: 3),
            new("移动端原型截图.png", "wangfang", 3.2, Png(90, 160, 0xFFFFFF, (0, 0, 90, 16, 0x111827), (8, 24, 74, 30, 0xDBEAFE), (8, 62, 74, 30, 0xDBEAFE), (8, 100, 74, 30, 0xDBEAFE), (0, 144, 90, 16, 0xE5E7EB)), "设计稿,前端", FileAccessLevel.Authorized, Downloads: 2),
            new("前端构建产物 1.4.0.zip", "zhangwei", 2.3, Zip(("index.html", "<!doctype html><title>XiHan Demo</title>"), ("assets/app.js", "console.log('demo build 1.4.0')")), "前端,发布", FileAccessLevel.Authorized, "主副本校验不通过，可切换到归档存储里的副本", FileStatus.Corrupted, Downloads: 1, CopyTo: DemoArchive),
            new("年会签到表（临时）.csv", "caixin", 1.2, Csv(["姓名", "部门", "签到时间"], ["林思远", "总部", "18:02"], ["王建国", "研发中心", "18:05"], ["杨青", "人力资源部", "17:58"]), "人事,活动", FileAccessLevel.Authenticated, "临时文件：年会结束后自动清理", ExpiresInDays: 5),
            new("机房巡检照片.png", "yuhang", 1.1, Png(160, 120, 0x334155, (10, 10, 40, 100, 0x0F172A), (60, 10, 40, 100, 0x0F172A), (110, 10, 40, 100, 0x0F172A), (18, 20, 8, 4, 0x22C55E), (68, 20, 8, 4, 0x22C55E), (118, 20, 8, 4, 0xEF4444)), "运维,巡检", FileAccessLevel.Authenticated, "3 号机柜告警灯亮，已报修"),
            new("周报-研发中心-第 49 周.md", "manager", 0.2, Text("# 研发中心周报（第 49 周）\n\n## 本周完成\n\n- 报表大屏：运营监控大屏上线\n- 文件库：多副本与校验\n\n## 下周计划\n\n- 移动端审批原型评审\n"), "周报", FileAccessLevel.Authenticated),
        ],
        [SampleTech] =
        [
            new("示例科技-产品手册.pdf", "zhoumin", 20.4, Pdf("Sample Tech Product Manual", "Installation, configuration and troubleshooting."), "产品", FileAccessLevel.Authenticated, Downloads: 7),
            new("团队合影.png", "sunli", 11.2, Png(160, 100, 0x93C5FD, (0, 70, 160, 30, 0x166534), (20, 40, 16, 30, 0x1F2937), (50, 36, 16, 34, 0x1F2937), (80, 38, 16, 32, 0x1F2937), (110, 40, 16, 30, 0x1F2937)), "团队", FileAccessLevel.Authenticated, Downloads: 4),
            new("项目周报.md", "qianlei", 2.1, Text("# 项目周报\n\n- 完成客户现场部署\n- 下周开始验收\n"), "周报", FileAccessLevel.Authenticated),
        ],
    };

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没打开演示数据就什么都不写
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 平台、演示租户与示例科技各起一次独立的调用，哪一侧失败就停下报出来
        foreach (var side in new[] { TenantIds.Platform, DemoRoster.TenantId, SampleTech })
        {
            var seeded = await runner.RunAsync(side, SeedSideAsync, context.CancellationToken).ConfigureAwait(false);
            if (seeded.IsFailure)
            {
                return seeded;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 一侧按登录名索引的用户 ID（含停用的）
    /// </summary>
    /// <param name="context">这一侧的调用上下文</param>
    /// <returns>登录名到用户 ID</returns>
    internal static async Task<Dictionary<string, Guid>> UsersOfAsync(InvocationContext context)
    {
        // 目录一次最多给 200 个，不在里面的人按找不到处理，由调用方跳过
        var found = await context.Services.GetRequiredService<IUserDirectory>().SearchInSideAsync(SideRows.SideOf(context), null, 200, context.CancellationToken).ConfigureAwait(false);
        var users = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var user in found)
        {
            users.TryAdd(user.UserName, user.Id);
        }

        return users;
    }

    /// <summary>
    /// 以上传人的身份把一份演示内容写进这一侧
    /// </summary>
    /// <remarks>
    /// 上传时间按写入那一刻记，要往前推的接着调 <see cref="BackdateAsync"/>
    /// </remarks>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="uploader">上传人</param>
    /// <param name="name">原始文件名</param>
    /// <param name="content">内容</param>
    /// <param name="details">附加信息</param>
    /// <param name="source">来源（缺省是上传）</param>
    /// <returns>新文件</returns>
    internal static async Task<Result<SysFile>> UploadAsync(InvocationContext context, Guid uploader, string name, byte[] content, FileDetails details, string? source = null)
    {
        var files = context.Services.GetRequiredService<FileService>();
        using (AuditorStamp.Enter(uploader.ToString()))
        {
            using var stream = new MemoryStream(content, writable: false);
            return await files.UploadAsync(context, stream, name, null, details, FileTypeRule.Trusted, source: source).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 把文件的上传时间、下载计数与状态改成演示的值
    /// </summary>
    /// <remarks>
    /// 主副本的写入与校验时间跟着上传时间走
    /// </remarks>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="fileId">文件</param>
    /// <param name="at">上传时间</param>
    /// <param name="downloads">下载次数</param>
    /// <param name="lastDownload">最近一次下载时间</param>
    /// <param name="status">状态</param>
    /// <returns>完成</returns>
    internal static async Task BackdateAsync(InvocationContext context, Guid fileId, DateTimeOffset at, int downloads, DateTimeOffset? lastDownload, FileStatus status)
    {
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        var cancellationToken = context.CancellationToken;
        await unitOfWork.ConnectionFor(typeof(SysFile)).Updateable<SysFile>()
            .SetColumns(f => new SysFile { CreatedAt = at, DownloadCount = downloads, LastDownloadedAt = lastDownload, Status = status })
            .Where(f => f.Id == fileId)
            .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        await unitOfWork.ConnectionFor(typeof(SysFileStorage)).Updateable<SysFileStorage>()
            .SetColumns(s => new SysFileStorage { CreatedAt = at, VerifiedAt = at })
            .Where(s => s.FileId == fileId && s.IsPrimary)
            .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 写一侧的演示存储配置与文件
    /// </summary>
    /// <param name="context">这一侧的调用上下文</param>
    /// <returns>哪一步写入失败就返回那个失败</returns>
    private static async ValueTask<Result> SeedSideAsync(InvocationContext context)
    {
        var side = SideRows.SideOf(context);
        // 存储配置先写：文件的第二份副本要复制到里面的归档存储
        var configs = await EnsureConfigsAsync(context, side).ConfigureAwait(false);
        if (!configs.TryGetValue(out var byCode))
        {
            return configs.Error!;
        }

        if (!Files.TryGetValue(side, out var plan))
        {
            return Result.Success();
        }

        var cancellationToken = context.CancellationToken;
        var db = context.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysFile));
        // 名字是中文，IN 的值走参数：SqlSugar 拼成字面量时不带 N 前缀，SQL Server 的非中文排序规则下匹配不到
        var names = plan.Select(static f => f.Name).ToList();
        var written = (await db.Queryable<SysFile>().ClearFilter().Where(f => f.TenantId == side && SqlFunc.ContainsArrayUseSqlParameters(names, f.OriginalName)).Select(f => f.OriginalName).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);
        var users = await UsersOfAsync(context).ConfigureAwait(false);
        var service = context.Services.GetRequiredService<FileService>();
        var now = context.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var uploaded = new Dictionary<string, SysFile>(StringComparer.Ordinal);
        foreach (var demo in plan)
        {
            // 写过（含已删除的），或上传人的账号已被删掉，都跳过
            if (written.Contains(demo.Name) || !users.TryGetValue(demo.Uploader, out var uploader))
            {
                continue;
            }

            var at = now.AddHours(-demo.DaysAgo * 24);
            var details = new FileDetails(demo.Access, demo.ExpiresInDays is not null, demo.ExpiresInDays is { } days ? now.AddDays(days) : null, demo.Tags, demo.Remark);
            var created = await WriteAsync(context, service, demo, uploader, details).ConfigureAwait(false);
            if (!created.TryGetValue(out var file))
            {
                return created.Error!;
            }

            uploaded[demo.Name] = file;
            // 先照常上传，再把时间往前推；最近一次下载放在上传到现在的七成处
            var lastDownload = demo.Downloads > 0 ? at + ((now - at) * 0.7) : (DateTimeOffset?)null;
            await BackdateAsync(context, file.Id, at, demo.Downloads, lastDownload, demo.Status).ConfigureAwait(false);
            // 复制按内存里的文件（还是正常状态）读主副本，所以放在改状态之后也能复制
            var copied = await CopyAsync(context, service, demo, file, byCode, at).ConfigureAwait(false);
            if (copied.IsFailure)
            {
                return copied;
            }
        }

        return Result.Success();

        // 写一份演示文件：指明与别的文件内容相同的走秒传，其余照普通上传
        async Task<Result<SysFile>> WriteAsync(InvocationContext ctx, FileService files, DemoLibraryFile demo, Guid uploader, FileDetails details)
        {
            // 秒传：同一侧已有相同内容的文件就共用它的对象；没有（原件被删了）照普通上传
            if (demo.SharesContentOf is { } original && uploaded.TryGetValue(original, out var source))
            {
                Result<Maybe<SysFile>> fast;
                using (AuditorStamp.Enter(uploader.ToString()))
                {
                    fast = await files.FastUploadAsync(ctx, source.Hash, source.Size, demo.Name, null, details, FileTypeRule.Trusted).ConfigureAwait(false);
                }

                if (!fast.TryGetValue(out var hit))
                {
                    return fast.Error!;
                }

                if (hit.TryGetValue(out var shared))
                {
                    return shared;
                }
            }

            var content = await demo.Content(ctx.CancellationToken).ConfigureAwait(false);
            return await UploadAsync(ctx, uploader, demo.Name, content, details).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 按演示数据的要求给文件加第二份副本
    /// </summary>
    /// <remarks>
    /// 复制到归档存储；已损坏的文件把主副本记为校验失败，留着这份正常的可以切换过去
    /// </remarks>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="files">文件服务</param>
    /// <param name="demo">演示文件</param>
    /// <param name="file">刚写好的文件</param>
    /// <param name="configs">这一侧的存储配置，按编码索引</param>
    /// <param name="at">文件的上传时间，副本的时间由它往后推</param>
    /// <returns>复制失败时返回那个失败</returns>
    private static async Task<Result> CopyAsync(InvocationContext context, FileService files, DemoLibraryFile demo, SysFile file, IReadOnlyDictionary<string, SysStorageConfig> configs, DateTimeOffset at)
    {
        // 没要求第二份，或归档存储已被运营删掉，就只留主副本
        if (demo.CopyTo is null || !configs.TryGetValue(demo.CopyTo, out var target))
        {
            return Result.Success();
        }

        var copied = await files.CopyAsync(file, target.Id, context.CancellationToken).ConfigureAwait(false);
        if (!copied.TryGetValue(out var copy))
        {
            return copied.Error!;
        }

        var db = context.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysFileStorage));
        var copyAt = at.AddHours(6);
        var copyId = copy.Storage.Id;
        var copyStatus = demo.CopyDisabled ? FileStorageStatus.Unavailable : FileStorageStatus.Normal;
        // 复制与校验算在上传后 6 小时，个别副本演示停用状态
        await db.Updateable<SysFileStorage>()
            .SetColumns(s => new SysFileStorage { CreatedAt = copyAt, VerifiedAt = copyAt, Status = copyStatus })
            .Where(s => s.Id == copyId)
            .ExecuteCommandAsync(context.CancellationToken).ConfigureAwait(false);
        // 主副本的校验不通过是后来（上传后 30 小时）发现的，原因写成哈希对不上
        if (demo.Status == FileStatus.Corrupted)
        {
            var fileId = file.Id;
            var checkedAt = at.AddHours(30);
            await db.Updateable<SysFileStorage>()
                .SetColumns(s => new SysFileStorage { Status = FileStorageStatus.VerificationFailed, VerifiedAt = checkedAt, Remark = "hash-mismatch" })
                .Where(s => s.FileId == fileId && s.IsPrimary)
                .ExecuteCommandAsync(context.CancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 补齐一侧的演示存储配置
    /// </summary>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="side">侧</param>
    /// <returns>现有的与新写的配置，按编码索引；写入失败时返回那个失败</returns>
    private static async Task<Result<IReadOnlyDictionary<string, SysStorageConfig>>> EnsureConfigsAsync(InvocationContext context, string side)
    {
        var repository = context.Services.GetRequiredService<IRepository<SysStorageConfig, Guid>>();
        var service = context.Services.GetRequiredService<StorageConfigService>();
        var cancellationToken = context.CancellationToken;
        var plan = StorageConfigs.TryGetValue(side, out var listed) ? listed : [];
        var codes = plan.Select(static c => c.Code).ToList();
        // 连已软删除的一起查：可用的进 byCode，出现过的编码都进 taken，运营删掉的不再补
        var query = EntityQuery.All<SysStorageConfig>().Where(new Specification<SysStorageConfig>(c => c.OwnerTenantId == side && codes.Contains(c.Code))) with { IncludeDeleted = true };
        var existing = await repository.ListAsync(query, cancellationToken).ConfigureAwait(false);
        var byCode = existing.Where(static c => !c.IsDeleted).ToDictionary(static c => c.Code, StringComparer.Ordinal);
        var taken = existing.Select(static c => c.Code).ToHashSet(StringComparer.Ordinal);
        foreach (var demo in plan.Where(c => !taken.Contains(c.Code)))
        {
            // 远程存储必须填密钥才建得出来，这里填占位值；都是停用的，不会真的去连
            var remote = demo.Type != StorageType.Local;
            var definition = new StorageConfigDefinition(demo.Code, demo.Name, demo.Type, demo.Endpoint, demo.Region, demo.Bucket, remote ? PlaceholderKeyId : null, remote ? PlaceholderSecret : null, demo.Order, demo.Remark, demo.ConditionalWrites);
            var created = await service.CreateAsync(side, definition, isDefault: false, demo.Active ? StorageConfigStatus.Active : StorageConfigStatus.Disabled, cancellationToken).ConfigureAwait(false);
            if (!created.TryGetValue(out var config))
            {
                return created.Error!;
            }

            byCode[config.Code] = config;
        }

        return byCode;
    }

    /// <summary>
    /// 文本文件的内容，用到时才生成
    /// </summary>
    /// <param name="text">文本</param>
    /// <returns>生成内容的函数</returns>
    private static Func<CancellationToken, Task<byte[]>> Text(string text) => _ => Task.FromResult(DemoFileContents.Text(text));

    /// <summary>
    /// PDF 文件的内容，用到时才生成
    /// </summary>
    /// <param name="title">标题</param>
    /// <param name="lines">正文各行</param>
    /// <returns>生成内容的函数</returns>
    private static Func<CancellationToken, Task<byte[]>> Pdf(string title, params string[] lines) => _ => Task.FromResult(DemoFileContents.Pdf(title, lines));

    /// <summary>
    /// PNG 图片的内容，用到时才生成
    /// </summary>
    /// <param name="width">宽</param>
    /// <param name="height">高</param>
    /// <param name="background">底色（RGB）</param>
    /// <param name="blocks">色块：左上角、宽高与颜色</param>
    /// <returns>生成内容的函数</returns>
    private static Func<CancellationToken, Task<byte[]>> Png(int width, int height, int background, params (int X, int Y, int W, int H, int Rgb)[] blocks)
        => _ => Task.FromResult(DemoFileContents.Png(width, height, background, blocks));

    /// <summary>
    /// ZIP 压缩包的内容，用到时才生成
    /// </summary>
    /// <param name="entries">条目名与文本内容</param>
    /// <returns>生成内容的函数</returns>
    private static Func<CancellationToken, Task<byte[]>> Zip(params (string Name, string Content)[] entries) => _ => Task.FromResult(DemoFileContents.Zip(entries));

    /// <summary>
    /// CSV 表格的内容，用到时才生成
    /// </summary>
    /// <param name="rows">各行，首行是表头</param>
    /// <returns>生成内容的函数</returns>
    private static Func<CancellationToken, Task<byte[]>> Csv(params string[][] rows) => cancellationToken => DemoFileContents.TableAsync(ExportFormat.Csv, rows, cancellationToken);

    /// <summary>
    /// XLSX 表格的内容，用到时才生成
    /// </summary>
    /// <param name="rows">各行，首行是表头</param>
    /// <returns>生成内容的函数</returns>
    private static Func<CancellationToken, Task<byte[]>> Sheet(params string[][] rows) => cancellationToken => DemoFileContents.TableAsync(ExportFormat.Xlsx, rows, cancellationToken);
}
