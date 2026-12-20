// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Seeding;

/// <summary>
/// 演示数据的名册：租户、成员、部门、岗位与角色
/// </summary>
/// <remarks>
/// 各包的演示种子都按这里的登录名、编码引用同一批人和组织，数据之间才对得上：
/// 部门负责人、任职、角色、流程经办人、聊天成员、通知收件人与日志操作人都是名册里的人
/// 只在 <c>BasicApp:Seed:EnableDemoData</c> 打开时写入；密码公开，正式环境保持缺省关闭
/// </remarks>
public static class DemoRoster
{
    /// <summary>
    /// 主演示租户 ID
    /// </summary>
    public const string TenantId = "demo";

    /// <summary>
    /// 各租户管理员的登录名
    /// </summary>
    public const string AdminUserName = "admin";

    /// <summary>
    /// 演示账号的公开密码
    /// </summary>
    public const string Password = "Demo@123456";

    /// <summary>
    /// 演示对接方「ERP 集成」的开放接口 AppKey
    /// </summary>
    /// <remarks>
    /// 四个对接方的 AppKey 由 Identity 的演示种子写成凭证，审计的演示种子按它们写开放接口调用日志
    /// </remarks>
    public const string ErpAppKey = "ak_demoErpIntegration000001";

    /// <summary>
    /// 演示对接方「BI 报表同步」的开放接口 AppKey
    /// </summary>
    public const string BiAppKey = "ak_demoBiReportSync00000001";

    /// <summary>
    /// 演示对接方「客户门户」的开放接口 AppKey
    /// </summary>
    public const string PortalAppKey = "ak_demoCustomerPortal000001";

    /// <summary>
    /// 演示对接方「旧版 OA 对接」的开放接口 AppKey
    /// </summary>
    public const string LegacyAppKey = "ak_demoLegacyOa000000000001";

    /// <summary>
    /// 演示数据的说明，写进租户、部门等带说明字段的首行
    /// </summary>
    public const string Remark = "打开 BasicApp:Seed:EnableDemoData 时写入的演示数据。";

    /// <summary>
    /// 普通员工的角色编码
    /// </summary>
    public const string EmployeeRole = "employee";

    /// <summary>
    /// 人事专员的角色编码
    /// </summary>
    public const string HrSpecialistRole = "hr_specialist";

    /// <summary>
    /// 部门经理的角色编码
    /// </summary>
    public const string DepartmentManagerRole = "dept_manager";

    /// <summary>
    /// 财务的角色编码
    /// </summary>
    public const string FinanceRole = "finance";

    /// <summary>
    /// 销售的角色编码
    /// </summary>
    public const string SalesRole = "sales";

    /// <summary>
    /// 审计员的角色编码
    /// </summary>
    public const string AuditorRole = "auditor";

    /// <summary>
    /// 实习生的角色编码（停用状态）
    /// </summary>
    public const string InternRole = "intern";

    /// <summary>
    /// 主演示租户之外的演示租户
    /// </summary>
    /// <remarks>
    /// 覆盖各套餐与租户状态：正常、即将到期、已到期、已停用
    /// </remarks>
    public static IReadOnlyList<DemoTenant> OtherTenants { get; } =
    [
        new("sample-tech", "示例科技有限公司", "pro", DemoTenantState.Active, "sample-tech.example.com", null, [("zhoumin", "周敏"), ("qianlei", "钱磊"), ("sunli", "孙丽"), ("wuqiang", "吴强"), ("zhenglin", "郑琳")], "专业版客户，绑定了自有域名。"),
        new("startup", "初创工作室", "free", DemoTenantState.Active, null, null, [("lixiao", "李晓"), ("wangpeng", "王鹏")], "免费版客户。"),
        new("trial", "试用客户", "basic", DemoTenantState.Active, null, 5, [("chenhao", "陈浩")], "基础版试用，五天后到期。"),
        new("edu", "启明教育培训学校", "basic", DemoTenantState.Expired, null, -12, [("liuqing", "刘青"), ("zhanghua", "张华")], "基础版，已过期未续费。"),
        new("retail", "连锁零售集团", "enterprise", DemoTenantState.Suspended, "retail.example.com", 180, [("huangbin", "黄斌"), ("xujing", "徐静"), ("majun", "马骏")], "企业版，因欠费暂停服务。"),
    ];

    /// <summary>
    /// 主演示租户的部门树
    /// </summary>
    /// <remarks>
    /// 父部门排在子部门之前；负责人按登录名引用 <see cref="People"/>
    /// </remarks>
    public static IReadOnlyList<DemoDepartment> Departments { get; } =
    [
        new("hq", "总部", "Headquarters", null, "admin", 0, true),
        new("rd", "研发中心", "Center", "hq", "manager", 10, true),
        new("rd-fe", "前端组", "Team", "rd", "zhangwei", 11, true),
        new("rd-be", "后端组", "Team", "rd", "liuyang", 12, true),
        new("rd-qa", "测试组", "Team", "rd", "chenjing", 13, true),
        new("product", "产品部", "Department", "hq", "huangli", 20, true),
        new("mkt", "市场部", "Department", "hq", "maxiaoyu", 30, true),
        new("mkt-east", "华东大区", "Branch", "mkt", "hejun", 31, true),
        new("mkt-south", "华南大区", "Branch", "mkt", "guoqiang", 32, true),
        new("sales", "销售部", "Department", "hq", "songtao", 40, true),
        new("hr", "人力资源部", "Department", "hq", "yangqing", 50, true),
        new("fin", "财务部", "Department", "hq", "denghui", 60, true),
        new("ops", "运维部", "Department", "hq", "jiangbo", 70, true),
        new("it-legacy", "信息中心（已撤并）", "Department", "hq", null, 90, false),
    ];

    /// <summary>
    /// 主演示租户的岗位
    /// </summary>
    public static IReadOnlyList<DemoPosition> Positions { get; } =
    [
        new("gm", "总经理", 0, true),
        new("director", "总监", 5, true),
        new("manager", "经理", 10, true),
        new("engineer", "工程师", 20, true),
        new("designer", "设计师", 22, true),
        new("specialist", "专员", 30, true),
        new("sales-rep", "销售代表", 32, true),
        new("accountant", "会计", 34, true),
        new("intern", "实习生", 40, true),
        new("consultant", "外包顾问", 50, false),
    ];

    /// <summary>
    /// 主演示租户的成员
    /// </summary>
    /// <remarks>
    /// 前四个是流程演示的固定经办人：<c>admin</c> 总经理、<c>manager</c> 研发中心经理、<c>lead</c> 研发中心工程师、<c>hr</c> 人事专员
    /// 状态覆盖正常、停用（离职）与锁定；<see cref="DemoPerson.LastLoginDaysAgo"/> 为空的从未登录
    /// </remarks>
    public static IReadOnlyList<DemoPerson> People { get; } =
    [
        new("admin", "演示管理员", "林思远", "hq", "gm", "0001", "M", DemoPersonState.Active, 2180, 0, "P9", [DepartmentManagerRole]),
        new("manager", "演示经理", "王建国", "rd", "manager", "0002", "M", DemoPersonState.Active, 1650, 0, "P8", [EmployeeRole, DepartmentManagerRole]),
        new("lead", "演示主管", "李明轩", "rd", "engineer", "0003", "M", DemoPersonState.Active, 1220, 1, "P7", [EmployeeRole]),
        new("hr", "演示人事", "赵雅琴", "hr", "specialist", "0004", "F", DemoPersonState.Active, 980, 0, "P5", [EmployeeRole, HrSpecialistRole]),
        new("zhangwei", "张伟", "张伟", "rd-fe", "manager", "0101", "M", DemoPersonState.Active, 1480, 0, "P7", [EmployeeRole, DepartmentManagerRole]),
        new("wangfang", "王芳", "王芳", "rd-fe", "engineer", "0102", "F", DemoPersonState.Active, 860, 1, "P6", [EmployeeRole]),
        new("lina", "李娜", "李娜", "rd-fe", "designer", "0103", "F", DemoPersonState.Active, 640, 3, "P5", [EmployeeRole]),
        new("zhaolei", "赵磊", "赵磊", "rd-fe", "intern", "0104", "M", DemoPersonState.Active, 45, 2, "P2", [EmployeeRole, InternRole]),
        new("liuyang", "刘洋", "刘洋", "rd-be", "manager", "0111", "M", DemoPersonState.Active, 1390, 0, "P7", [EmployeeRole, DepartmentManagerRole]),
        new("sunhao", "孙浩", "孙浩", "rd-be", "engineer", "0112", "M", DemoPersonState.Active, 720, 0, "P6", [EmployeeRole]),
        new("zhoujie", "周杰", "周杰", "rd-be", "engineer", "0113", "M", DemoPersonState.Locked, 530, 6, "P5", [EmployeeRole]),
        new("wuting", "吴婷", "吴婷", "rd-be", "engineer", "0114", "F", DemoPersonState.Active, 410, 1, "P5", [EmployeeRole]),
        new("chenjing", "陈静", "陈静", "rd-qa", "manager", "0121", "F", DemoPersonState.Active, 1100, 0, "P7", [EmployeeRole, DepartmentManagerRole]),
        new("xuming", "徐明", "徐明", "rd-qa", "engineer", "0122", "M", DemoPersonState.Active, 380, 4, "P5", [EmployeeRole]),
        new("huangli", "黄丽", "黄丽", "product", "director", "0201", "F", DemoPersonState.Active, 1560, 0, "P8", [EmployeeRole, DepartmentManagerRole]),
        new("zhengkai", "郑凯", "郑凯", "product", "specialist", "0202", "M", DemoPersonState.Active, 300, 2, "P5", [EmployeeRole]),
        new("maxiaoyu", "马晓宇", "马晓宇", "mkt", "director", "0301", "M", DemoPersonState.Active, 1720, 1, "P8", [EmployeeRole, DepartmentManagerRole]),
        new("hejun", "何军", "何军", "mkt-east", "manager", "0311", "M", DemoPersonState.Active, 990, 1, "P7", [EmployeeRole, DepartmentManagerRole]),
        new("luoqian", "罗倩", "罗倩", "mkt-east", "specialist", "0312", "F", DemoPersonState.Active, 270, 5, "P4", [EmployeeRole]),
        new("guoqiang", "郭强", "郭强", "mkt-south", "manager", "0321", "M", DemoPersonState.Active, 870, 2, "P7", [EmployeeRole, DepartmentManagerRole]),
        new("linxue", "林雪", "林雪", "mkt-south", "specialist", "0322", "F", DemoPersonState.Disabled, 610, 40, "P4", [EmployeeRole]),
        new("songtao", "宋涛", "宋涛", "sales", "director", "0401", "M", DemoPersonState.Active, 1300, 0, "P8", [EmployeeRole, DepartmentManagerRole, SalesRole]),
        new("tangmin", "唐敏", "唐敏", "sales", "sales-rep", "0402", "F", DemoPersonState.Active, 520, 0, "P5", [EmployeeRole, SalesRole]),
        new("hanbing", "韩冰", "韩冰", "sales", "sales-rep", "0403", "M", DemoPersonState.Active, 460, 1, "P5", [EmployeeRole, SalesRole]),
        new("fengyu", "冯宇", "冯宇", "sales", "sales-rep", "0404", "M", DemoPersonState.Active, 120, null, "P3", [EmployeeRole, SalesRole]),
        new("yangqing", "杨青", "杨青", "hr", "director", "0501", "F", DemoPersonState.Active, 1840, 0, "P8", [EmployeeRole, DepartmentManagerRole, HrSpecialistRole]),
        new("caixin", "蔡欣", "蔡欣", "hr", "specialist", "0502", "F", DemoPersonState.Active, 350, 3, "P4", [EmployeeRole]),
        new("denghui", "邓辉", "邓辉", "fin", "director", "0601", "M", DemoPersonState.Active, 2010, 0, "P8", [EmployeeRole, DepartmentManagerRole, FinanceRole, AuditorRole]),
        new("xiaoyan", "肖燕", "肖燕", "fin", "accountant", "0602", "F", DemoPersonState.Active, 760, 1, "P5", [EmployeeRole, FinanceRole]),
        new("pengfei", "彭飞", "彭飞", "fin", "accountant", "0603", "M", DemoPersonState.Active, 230, 7, "P4", [EmployeeRole, FinanceRole]),
        new("jiangbo", "蒋波", "蒋波", "ops", "manager", "0701", "M", DemoPersonState.Active, 1250, 0, "P7", [EmployeeRole, DepartmentManagerRole]),
        new("yuhang", "余航", "余航", "ops", "engineer", "0702", "M", DemoPersonState.Active, 580, 0, "P5", [EmployeeRole]),
        new("duwei", "杜威", "杜威", "it-legacy", "consultant", "0901", "M", DemoPersonState.Disabled, 1900, 120, "P6", []),
    ];

    /// <summary>
    /// 兼任：成员在主部门之外的任职（非主部门）
    /// </summary>
    public static IReadOnlyList<(string UserName, string Department, string Position)> SecondaryAssignments { get; } =
    [
        ("huangli", "rd", "director"),
        ("manager", "product", "manager"),
        ("yuhang", "rd-be", "engineer"),
        ("caixin", "fin", "specialist"),
    ];

    /// <summary>
    /// 平台一侧的演示人员
    /// </summary>
    /// <remarks>
    /// 注册地是平台；<c>platform.support</c> 是 <c>sample-tech</c> 与 <c>retail</c> 的运维支持成员
    /// </remarks>
    public static IReadOnlyList<DemoPlatformPerson> PlatformStaff { get; } =
    [
        new("platform.ops", "平台运维", "M", DemoPersonState.Active, 0),
        new("platform.support", "客户支持", "F", DemoPersonState.Active, 1),
        new("platform.audit", "平台审计", "F", DemoPersonState.Active, 3),
        new("platform.dev", "外包开发", "M", DemoPersonState.Disabled, 60),
    ];

    /// <summary>
    /// 跨租户成员：注册地在主演示租户、以普通成员加入另一个租户的人
    /// </summary>
    public static IReadOnlyList<(string UserName, string TenantId)> CrossTenantMembers { get; } =
    [
        ("manager", "sample-tech"),
        ("songtao", "retail"),
    ];

    /// <summary>
    /// 主演示租户里开了双因素的人，与是几天前开的
    /// </summary>
    /// <remarks>
    /// 身份的演示种子据此开启，审计的演示种子据此给他们的登录写上二次验证；邓辉是重置之后重新开启的那一次
    /// </remarks>
    public static IReadOnlyDictionary<string, int> TwoFactorEnabledDaysAgo { get; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["denghui"] = 3,
        ["yangqing"] = 90,
        ["jiangbo"] = 160,
        ["xiaoyan"] = 40,
        ["chenjing"] = 200,
    };

    /// <summary>
    /// 主演示租户里的成员演示邮箱
    /// </summary>
    /// <remarks>
    /// 用保留域名 <c>example.com</c>，不会发到真实邮箱
    /// </remarks>
    /// <param name="userName">登录名</param>
    /// <param name="tenantId">成员所在的租户；不填即主演示租户</param>
    /// <returns>邮箱</returns>
    public static string EmailOf(string userName, string tenantId = TenantId) => $"{userName}@{tenantId}.example.com";

    /// <summary>
    /// 演示手机号：按名册里的次序编的虚构号码
    /// </summary>
    /// <param name="index">在名册里的次序</param>
    /// <returns>手机号</returns>
    public static string PhoneOf(int index) => $"1380013{index:D4}";

    /// <summary>
    /// 按登录名找主演示租户的成员
    /// </summary>
    /// <param name="userName">登录名</param>
    /// <returns>成员；名册里没有为 <see langword="null"/></returns>
    public static DemoPerson? Find(string userName) => People.FirstOrDefault(p => string.Equals(p.UserName, userName, StringComparison.Ordinal));
}

/// <summary>
/// 演示人员的账号状态
/// </summary>
public enum DemoPersonState
{
    /// <summary>
    /// 正常
    /// </summary>
    Active = 0,

    /// <summary>
    /// 停用（离职）
    /// </summary>
    Disabled = 1,

    /// <summary>
    /// 锁定（连续输错密码）
    /// </summary>
    Locked = 2,
}

/// <summary>
/// 演示租户的状态
/// </summary>
public enum DemoTenantState
{
    /// <summary>
    /// 正常
    /// </summary>
    Active = 0,

    /// <summary>
    /// 已停用
    /// </summary>
    Suspended = 1,

    /// <summary>
    /// 已到期
    /// </summary>
    Expired = 2,
}

/// <summary>
/// 演示租户
/// </summary>
/// <param name="TenantId">租户 ID</param>
/// <param name="Name">名称</param>
/// <param name="Edition">套餐编码</param>
/// <param name="State">状态</param>
/// <param name="Domain">绑定的域名</param>
/// <param name="ExpiresInDays">距到期的天数，负数是已过期，空即长期</param>
/// <param name="Staff">管理员之外的成员：登录名与显示名</param>
/// <param name="Description">说明</param>
public sealed record DemoTenant(string TenantId, string Name, string Edition, DemoTenantState State, string? Domain, int? ExpiresInDays, IReadOnlyList<(string UserName, string DisplayName)> Staff, string Description);

/// <summary>
/// 演示部门
/// </summary>
/// <param name="Code">编码</param>
/// <param name="Name">名称</param>
/// <param name="Type">部门类型（枚举名）</param>
/// <param name="Parent">上级部门编码</param>
/// <param name="Leader">负责人登录名</param>
/// <param name="Order">排序</param>
/// <param name="Active">是否启用</param>
public sealed record DemoDepartment(string Code, string Name, string Type, string? Parent, string? Leader, int Order, bool Active);

/// <summary>
/// 演示岗位
/// </summary>
/// <param name="Code">编码</param>
/// <param name="Name">名称</param>
/// <param name="Order">排序</param>
/// <param name="Active">是否启用</param>
public sealed record DemoPosition(string Code, string Name, int Order, bool Active);

/// <summary>
/// 主演示租户的成员
/// </summary>
/// <param name="UserName">登录名</param>
/// <param name="DisplayName">显示名</param>
/// <param name="RealName">真实姓名</param>
/// <param name="Department">主部门编码</param>
/// <param name="Position">岗位编码</param>
/// <param name="EmployeeNumber">工号</param>
/// <param name="Gender">性别：<c>M</c> 男、<c>F</c> 女</param>
/// <param name="State">账号状态</param>
/// <param name="HiredDaysAgo">入职距今的天数</param>
/// <param name="LastLoginDaysAgo">最近登录距今的天数，空即从未登录</param>
/// <param name="JobGrade">职级</param>
/// <param name="Roles">角色编码（内置的所有者与管理员之外）</param>
public sealed record DemoPerson(string UserName, string DisplayName, string RealName, string Department, string Position, string EmployeeNumber, string Gender, DemoPersonState State, int HiredDaysAgo, int? LastLoginDaysAgo, string JobGrade, IReadOnlyList<string> Roles);

/// <summary>
/// 平台一侧的演示人员
/// </summary>
/// <param name="UserName">登录名</param>
/// <param name="DisplayName">显示名</param>
/// <param name="Gender">性别：<c>M</c> 男、<c>F</c> 女</param>
/// <param name="State">账号状态</param>
/// <param name="LastLoginDaysAgo">最近登录距今的天数</param>
public sealed record DemoPlatformPerson(string UserName, string DisplayName, string Gender, DemoPersonState State, int LastLoginDaysAgo);
