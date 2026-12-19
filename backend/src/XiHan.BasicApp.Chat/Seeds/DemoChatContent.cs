// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Contracts.Seeding;

namespace XiHan.BasicApp.Chat.Seeds;

/// <summary>
/// 演示聊天的剧本内容
/// </summary>
/// <remarks>
/// 人都取自演示名册：演示租户里是发布攻坚、兴趣群、全员群等日常协作，平台一侧是平台人员的值班沟通
/// 消息集中在最近两周的工作时间，今天的几条留作未读
/// </remarks>
internal static class DemoChatContent
{
    /// <summary>
    /// 发布攻坚群的群名
    /// </summary>
    public const string ReleaseGroup = "6.0 正式版发布攻坚";

    /// <summary>
    /// 解散了的群的群名
    /// </summary>
    public const string DissolvedGroup = "年会筹备小组";

    private const string Checklist =
        """
        # 发布检查清单

        ## 发布前
        - [x] 代码冻结，只合缺陷修复
        - [x] 全量回归通过（PostgreSQL、MySQL、SQL Server）
        - [x] 契约导出与前端生成物一致
        - [ ] 发布说明定稿
        - [ ] 通知客户成功团队

        ## 发布中
        - [ ] 备份平台库与各租户独立库
        - [ ] 灰度第一批租户，观察 30 分钟
        - [ ] 全量发布

        ## 发布后
        - [ ] 冒烟测试：登录、开通租户、成员审批、聊天
        - [ ] 监控大盘与告警观察 24 小时
        """;

    private const string ReleasePlan =
        """
        # 6.0 正式版发布计划

        ## 1. 时间
        - 代码冻结：发布前一天 18:00
        - 发布窗口：周四 20:00–22:00

        ## 2. 范围
        多库支持、插件签名校验、聊天通话、导出中心

        ## 3. 风险
        | 风险 | 影响 | 应对 |
        | --- | --- | --- |
        | 多库迁移 | 独立库租户升级失败 | 先灰度，失败的租户单独回滚 |
        | 插件签名 | 未签名的插件无法加载 | 发布前通知插件开发者重新签名 |

        ## 4. 回滚预案
        1. 停掉新版本实例，切回上一版镜像
        2. 恢复发布前的平台库与租户库备份
        3. 在发布群同步回滚结果
        """;

    private const string Attendance =
        """
        部门,应出勤人数,迟到人次,早退人次,请假天数,加班小时
        研发中心,16,3,0,4.5,126
        产品部,2,0,0,1,12
        市场部,6,2,1,2,18
        销售部,4,1,0,0.5,22
        人力资源部,3,0,0,1,6
        财务部,3,0,0,0,10
        运维部,2,0,0,0,34
        """;

    private const string Payments =
        """
        区域,客户,合同金额（万元）,已回款（万元）,回款率
        华东大区,示例科技有限公司,120,120,100%
        华东大区,启明教育培训学校,45,38,84%
        华南大区,连锁零售集团,260,190,73%
        华南大区,初创工作室,8,8,100%
        """;

    private const string AlertLog =
        """
        [03:12:05] ERROR order-service POST /api/orders 500 connection pool exhausted (100/100)
        [03:12:06] ERROR order-service POST /api/orders 500 connection pool exhausted (100/100)
        [03:12:40] WARN  db-proxy active connections 100/100, waiting 37
        [03:13:10] ERROR order-service GET /api/orders/7731 500 timeout after 30s
        [03:15:02] INFO  order-service pool recovered, active connections 64/100
        """;

    private const string ResultSample =
        """
        {
          "succeeded": false,
          "error": {
            "kind": "NotFound",
            "code": "IDENTITY_NOT_FOUND_101",
            "message": "用户不存在"
          }
        }
        """;

    private const string Invitations =
        """
        客户,区域,联系人,第一轮邀请,是否确认
        示例科技有限公司,华东,周敏,已发,是
        启明教育培训学校,华东,刘青,已发,否
        连锁零售集团,华南,黄斌,已发,是
        初创工作室,华南,李晓,已发,是
        试用客户,华东,陈浩,已发,否
        """;

    private const string Inspection =
        """
        租户,套餐,状态,成员数,存储用量,数据库
        demo,企业版,正常,33,62%,共享库
        sample-tech,专业版,正常,5,81%,独立库
        startup,免费版,正常,2,12%,共享库
        trial,基础版,即将到期,1,5%,共享库
        edu,基础版,已到期,2,85%,共享库
        retail,企业版,已暂停,3,47%,独立库
        """;

    /// <summary>
    /// 演示租户的聊天
    /// </summary>
    /// <param name="p">剧本，会话依次追加进去</param>
    public static void Tenant(DemoChatPlan p)
    {
        // 附件先准备好，同一份可以在几个会话里用
        var design = DemoChatFiles.DesignDraft();
        var loadTest = DemoChatFiles.LoadTest();
        var photo = DemoChatFiles.BadmintonPhoto();
        var booking = DemoChatFiles.CourtBooking();
        var shortVoice = DemoChatFiles.Voice("语音-4秒.wav", 4);
        var longVoice = DemoChatFiles.Voice("语音-6秒.wav", 6);
        var checklist = DemoChatFiles.Text("发布检查清单.md", "text/markdown", Checklist);
        var releasePlan = DemoChatFiles.Text("6.0发布计划.md", "text/markdown", ReleasePlan);
        var attendance = DemoChatFiles.Text("月度考勤汇总.csv", "text/csv", Attendance);
        var payments = DemoChatFiles.Text("季度回款明细.csv", "text/csv", Payments);
        var alertLog = DemoChatFiles.Text("线上告警-订单服务.txt", "text/plain", AlertLog);
        var resultSample = DemoChatFiles.Text("接口返回示例.json", "application/json", ResultSample);
        var invitations = DemoChatFiles.Text("展会邀约名单.csv", "text/csv", Invitations);

        // 单聊：每段先设成员状态（置顶、未读、隐藏），再按先后写消息
        var bossManager = p.Single("admin", "manager").Pinned("admin").Unread("admin", 2);
        bossManager.Say(p.At(6, 9, 12), "manager", "林总早，6.0 正式版的发布计划整理好了，下午发您过目。");
        bossManager.Say(p.At(6, 9, 15), "admin", "好的，重点把风险项和回滚预案写清楚。");
        bossManager.File(p.At(6, 15, 40), "manager", releasePlan);
        bossManager.Say(p.At(6, 15, 41), "manager", "风险主要在多库迁移和插件签名两块，回滚方案写在第 4 节。");
        bossManager.Say(p.At(5, 10, 5), "admin", "看完了，整体没问题。发布前一天再拉一次全量回归。").React("👍", "manager");
        bossManager.Say(p.At(5, 10, 7), "manager", "明白，回归由陈静那边负责，我盯进度。");
        bossManager.Call(p.At(2, 17, 30), "admin", ChatCallMedia.Voice, ChatCallEndReason.Completed, 512);
        bossManager.Say(p.At(1, 9, 20), "manager", "林总，今晚八点灰度第一批租户，进展我在发布群里同步。");
        bossManager.Say(p.At(1, 9, 22), "admin", "好，有问题随时打我电话。");
        bossManager.Say(p.Ago(95), "manager", "灰度一切正常，错误率 0.02%，比上周还低。");
        bossManager.Say(p.Ago(94), "manager", "下午三点开复盘会，您方便的话来听十分钟？");

        var bossHr = p.Single("admin", "hr").Unread("hr", 1);
        bossHr.Say(p.At(9, 10, 30), "hr", "林总，上个月的考勤汇总出来了，迟到率比前一个月下降了 1.2 个百分点。");
        bossHr.File(p.At(9, 10, 31), "hr", attendance);
        bossHr.Say(p.At(9, 11, 2), "admin", "收到。研发中心加班时长偏高，跟王建国聊一下调休安排。");
        bossHr.Say(p.At(9, 11, 5), "hr", "好的，我约他周四下午。");
        var nominees = bossHr.Say(p.At(3, 14, 20), "hr", "年终评优的提名名单需要您确认，周五前给我就行。");
        bossHr.Say(p.At(3, 16, 45), "admin", "名单看过了，再补一个蔡欣，入职不久但表现很突出。").Reply(nominees).Edit(3);
        bossHr.Say(p.Ago(40), "admin", "另外下周一的新人入职培训，记得把赵磊也安排上。");

        var bossFinance = p.Single("admin", "denghui");
        bossFinance.Say(p.At(8, 9, 40), "denghui", "林总，上个月的费用报销已经全部审完，差旅超标的有 3 笔，明细写在审批备注里了。");
        bossFinance.Say(p.At(8, 9, 52), "admin", "超标的按制度走，差额个人承担。");
        bossFinance.Say(p.At(8, 9, 53), "denghui", "好的 👌");
        bossFinance.Say(p.At(4, 16, 10), "admin", "年底审计要用到聊天记录，系统里能直接查吗？");
        bossFinance.Say(p.At(4, 16, 18), "denghui", "可以，聊天审计里能按会话、发送人和时间筛，撤回的消息和通话记录也查得到。");
        bossFinance.Say(p.At(4, 16, 19), "admin", "那就好。").React("👍", "denghui");

        // 种类最全的一段：代码块、回复、回应、语音、撤回，加上未接、拒接与接通的通话；cause 与 fix 留给后面合并转发
        var rdPair = p.Single("manager", "lead").Pinned("manager").Unread("lead", 2);
        rdPair.Say(p.At(12, 10, 15), "manager", "明轩，SQL Server 上集成测试慢的问题查得怎么样了？");
        var cause = rdPair.Say(p.At(12, 10, 21), "lead", "定位到了，每条语句都在现编译执行计划，测试库开强制参数化就好。");
        var fix = rdPair.Say(p.At(12, 10, 22), "lead", "修复只要一行：\n```sql\nALTER DATABASE [xihan_test] SET PARAMETERIZATION FORCED;\n```\n全量集成测试从 58 分钟降到 41 分钟。").Pin("lead");
        rdPair.Say(p.At(12, 10, 30), "manager", "漂亮，记到排障手册里。").Reply(fix).React("🎉", "lead");
        rdPair.Voice(p.At(11, 14, 0), "lead", shortVoice);
        rdPair.Say(p.At(11, 14, 2), "manager", "听到了，下午三点会议室见。");
        rdPair.Call(p.At(10, 20, 45), "manager", ChatCallMedia.Video, ChatCallEndReason.Missed);
        rdPair.Say(p.At(10, 20, 50), "manager", "明天早上的站会改到十点。").Recall(1);
        rdPair.Say(p.At(10, 20, 52), "lead", "王总，刚才在路上没接到，有急事吗？");
        rdPair.Say(p.At(10, 20, 55), "manager", "不急，明早当面说。");
        var review = rdPair.Say(p.At(7, 11, 30), "manager", "插件签名校验的方案帮我看一下，重点是密钥轮换那段。").Edit(2);
        rdPair.Say(p.At(7, 11, 48), "lead", "看完了，轮换期内新旧公钥并存没问题，建议再补一个证书过期告警。").Reply(review);
        rdPair.Call(p.At(3, 9, 5), "lead", ChatCallMedia.Voice, ChatCallEndReason.Rejected);
        rdPair.Say(p.At(3, 9, 6), "manager", "在开会，稍后回你。");
        rdPair.Call(p.At(3, 10, 20), "manager", ChatCallMedia.Voice, ChatCallEndReason.Completed, 365);
        rdPair.Say(p.At(1, 18, 10), "lead", "灰度脚本已经合进 dev，今晚我值班。");
        rdPair.Say(p.Ago(180), "manager", "辛苦了，复盘会的材料准备一下压测数据就行。");
        rdPair.Say(p.Ago(25), "manager", "今天早点回去休息。");

        var incident = p.Single("lead", "sunhao").Unread("lead", 1);
        incident.Say(p.At(5, 21, 10), "sunhao", "李哥，订单服务凌晨有一波 500，日志我导出来了。");
        incident.File(p.At(5, 21, 11), "sunhao", alertLog);
        incident.Say(p.At(5, 21, 30), "lead", "看了，是数据库连接池打满了。先把连接池上限调到 200，明天再加限流。");
        incident.Say(p.At(5, 21, 31), "lead", "```json\n\"ConnectionStrings\": {\n  \"Default\": \"Host=db;Pooling=true;Maximum Pool Size=200\"\n}\n```");
        incident.Say(p.At(5, 21, 40), "sunhao", "改完了，错误率已经降下来了。").React("👍", "lead");
        incident.Say(p.At(4, 10, 0), "sunhao", "限流的合并请求提了，帮忙看一下。");
        incident.Say(p.At(4, 11, 20), "lead", "看过了，已合并。");
        incident.Say(p.Ago(130), "sunhao", "李哥，明天的值班能跟你换一下吗？家里有点事。");

        var hrPair = p.Single("hr", "caixin").Unread("hr", 2);
        hrPair.Say(p.At(10, 9, 0), "caixin", "雅琴姐，下周一入职的三位新同事，工牌和电脑都申请好了。");
        hrPair.Say(p.At(10, 9, 3), "hr", "好的，入职培训的会议室也订一下。");
        hrPair.Say(p.At(10, 9, 30), "caixin", "订好了，三楼大会议室，上午九点半。").React("👍", "hr");
        hrPair.Say(p.At(2, 15, 15), "hr", "社保基数调整的通知，下班前发到全员群。");
        hrPair.Say(p.At(2, 15, 16), "caixin", "收到。");
        hrPair.Say(p.Ago(60), "caixin", "体检报名表收齐了，一共 27 人。");
        hrPair.Say(p.Ago(58), "caixin", "还有 4 个人没报，我明天再催一下。");

        var frontPair = p.Single("lead", "wangfang");
        frontPair.Say(p.At(8, 14, 10), "wangfang", "李哥，首页改版的设计稿出来了，你看看交互上有没有问题。");
        var draft = frontPair.Image(p.At(8, 14, 11), "wangfang", design);
        frontPair.Say(p.At(8, 14, 40), "lead", "卡片区的间距统一用组件库的令牌，别写死像素。").Reply(draft);
        frontPair.Say(p.At(8, 14, 42), "wangfang", "好的，我让李娜改一下。").React("👌", "lead");
        frontPair.Say(p.At(2, 11, 0), "lead", "新首页在预览环境上了吗？");
        frontPair.Say(p.At(2, 11, 5), "wangfang", "上了，暗色模式也适配好了。");

        var bossSales = p.Single("admin", "songtao").Unread("admin", 2);
        bossSales.Say(p.At(7, 17, 20), "songtao", "林总，本季度的回款明细整理好了，华东超额完成，华南还差一点。");
        bossSales.File(p.At(7, 17, 21), "songtao", payments);
        bossSales.Say(p.At(7, 18, 5), "admin", "华南那边让郭强下周一给个追款计划。");
        bossSales.Say(p.At(7, 18, 6), "songtao", "好的。");
        bossSales.Call(p.At(1, 16, 30), "songtao", ChatCallMedia.Video, ChatCallEndReason.Cancelled);
        bossSales.Say(p.At(1, 16, 32), "songtao", "林总在忙就不打扰了，明天的客户拜访我先带唐敏去。");

        // 对方已离职停用，会话从列表里隐藏
        var farewell = p.Single("admin", "duwei").Hidden("admin");
        farewell.Say(p.At(13, 9, 30), "duwei", "林总，信息中心的交接文档都放在共享盘了，后续有问题可以找蒋波。");
        farewell.Say(p.At(13, 9, 45), "admin", "辛苦了，祝一切顺利。").React("🙏", "duwei");

        var scope = p.Single("manager", "huangli");
        scope.Say(p.At(9, 15, 0), "huangli", "王总，需求冻结清单拉了一版，插件市场放到下个版本做可以吗？");
        scope.Say(p.At(9, 15, 20), "manager", "可以，这个版本先保证稳定。");
        scope.Say(p.At(9, 15, 21), "huangli", "好，我同步给市场部。").React("👍", "manager");

        var qaPair = p.Single("chenjing", "xuming");
        qaPair.Say(p.At(4, 19, 0), "xuming", "静姐，回归用例跑完了，失败 2 条，都是已知问题。");
        qaPair.Say(p.At(4, 19, 10), "chenjing", "已知问题挂到缺陷单上，明天站会说一下。");
        qaPair.Say(p.At(4, 19, 11), "xuming", "好的。");

        var salesPair = p.Single("songtao", "tangmin");
        salesPair.Say(p.At(6, 13, 30), "tangmin", "宋总，明天拜访的客户资料我打印好了。");
        salesPair.Say(p.At(6, 13, 35), "songtao", "带上报价单，提前十分钟到。");
        salesPair.Voice(p.At(6, 13, 36), "tangmin", longVoice);
        salesPair.Call(p.At(5, 8, 40), "tangmin", ChatCallMedia.Voice, ChatCallEndReason.Interrupted, 95);
        salesPair.Say(p.At(5, 8, 43), "tangmin", "地铁里信号不好断了，我已经到客户楼下了。");

        var iconPair = p.Single("zhangwei", "lina");
        iconPair.Say(p.At(9, 16, 0), "lina", "张哥，图标库里缺几个业务图标，我先画了一版。");
        iconPair.Say(p.At(9, 16, 20), "zhangwei", "风格跟现有的统一一下，线宽用 1.5。");
        iconPair.Say(p.At(9, 16, 22), "lina", "好的，明天给你。");
        iconPair.Say(p.At(7, 10, 0), "lina", "图标改好了，已经提交到组件库仓库。");
        iconPair.Say(p.At(7, 10, 30), "zhangwei", "看了，没问题，合进去了。").React("👍", "lina");

        var apiPair = p.Single("liuyang", "wuting");
        apiPair.Say(p.At(6, 14, 0), "wuting", "刘哥，用户模块的接口改完了，失败都改成返回值了。");
        apiPair.Say(p.At(6, 14, 20), "liuyang", "好，记得补集成测试，覆盖一下没权限和查不到两种情况。");
        apiPair.Say(p.At(6, 14, 21), "wuting", "收到。");
        apiPair.Say(p.At(3, 11, 0), "wuting", "测试补完了，跑了一遍全过。");
        apiPair.Say(p.At(3, 11, 5), "liuyang", "👍 下午一起过一下代码。");

        var expoPair = p.Single("maxiaoyu", "hejun");
        expoPair.Say(p.At(8, 11, 0), "maxiaoyu", "何军，下个月的行业展会，华东这边能出几个人？");
        expoPair.Say(p.At(8, 11, 10), "hejun", "我和罗倩两个人，展台物料这周定稿。");
        expoPair.Say(p.At(8, 11, 12), "maxiaoyu", "好，预算控制在八万以内。");
        expoPair.Call(p.At(4, 15, 0), "maxiaoyu", ChatCallMedia.Video, ChatCallEndReason.Completed, 900);
        expoPair.Say(p.At(4, 15, 20), "hejun", "刚才说的展台方案改好了，发您邮箱了。");

        var collection = p.Single("songtao", "guoqiang");
        collection.Say(p.At(7, 9, 0), "songtao", "郭强，华南的追款计划今天能给我吗？");
        collection.Say(p.At(7, 9, 30), "guoqiang", "下午给您，连锁零售那边下周一当面谈。");
        collection.Say(p.At(7, 16, 0), "guoqiang", "追款计划发您邮箱了，分三期回款。");
        collection.Say(p.At(7, 16, 10), "songtao", "收到，按计划推进。");

        var ledger = p.Single("denghui", "xiaoyan");
        ledger.Say(p.At(6, 9, 30), "xiaoyan", "邓总，上个月的账已经结完了，报表放在财务共享盘。");
        ledger.Say(p.At(6, 10, 0), "denghui", "研发中心的差旅费比预算高了 15%，原因查一下。");
        ledger.Say(p.At(6, 10, 5), "xiaoyan", "好的，我对一下报销明细。");
        ledger.Say(p.At(5, 16, 0), "xiaoyan", "查过了，主要是去客户现场部署的出差，都有审批记录。");
        ledger.Say(p.At(5, 16, 10), "denghui", "那没问题，备注里写清楚。");

        var onboarding = p.Single("caixin", "zhaolei");
        onboarding.Say(p.At(11, 9, 10), "caixin", "赵磊你好，欢迎入职！入职资料清单发你了，今天下班前填好就行。");
        onboarding.Say(p.At(11, 9, 12), "zhaolei", "好的，谢谢蔡欣姐！");
        onboarding.Say(p.At(11, 11, 0), "zhaolei", "填好了，工牌什么时候能领？");
        onboarding.Say(p.At(11, 11, 5), "caixin", "明天上午到前台领。");
        onboarding.Say(p.At(10, 9, 20), "zhaolei", "工牌领到了 🙏").React("👍", "caixin");

        // 群聊。发布攻坚群：管理员、公告、邀请、置顶、多人通话与合并转发
        var release = p.Group(ReleaseGroup, "manager", p.At(13, 10, 0), "lead", "chenjing", "admin", "zhangwei", "liuyang", "sunhao", "wangfang", "xuming", "huangli", "jiangbo")
            .Admins("lead", "chenjing")
            .Describe("6.0 正式版发布协同：进度、风险与值班安排都在这里同步")
            .Pinned("admin", "lead")
            .Unread("admin", 3)
            .Unread("manager", 2)
            .Unread("lead", 3);
        release.Say(p.At(13, 10, 2), "manager", "各位，6.0 正式版定在下周四发布，这个群用来同步进度和风险，有问题直接 @ 我。");
        release.Say(p.At(13, 10, 5), "lead", "收到，后端的多库和插件两块我来盯。");
        release.Say(p.At(13, 10, 6), "chenjing", "测试排期下午发出来。");
        release.Announce(p.At(13, 10, 30), "manager", "发布窗口：下周四 20:00–22:00\n发布前一天 18:00 代码冻结，冻结后只合缺陷修复\n值班：后端李明轩、前端张伟、运维蒋波");
        release.File(p.At(13, 14, 0), "chenjing", checklist).Pin("manager");
        release.Say(p.At(13, 14, 1), "chenjing", "检查清单在这里，每项完成后在群里回复一下。");
        release.Invite(p.At(12, 9, 30), "manager", "yuhang", "wuting");
        release.Say(p.At(12, 9, 32), "yuhang", "大家好，我负责发布当天的运维值守。");
        release.Say(p.At(12, 9, 35), "wuting", "我来补后端的接口文档。");
        release.Say(p.At(11, 16, 20), "liuyang", "压测结果出来了，TPS 比上个版本高了 18%，P99 稳定在 120ms 以内。");
        var chart = release.Image(p.At(11, 16, 21), "liuyang", loadTest).React("🎉", "manager").React("👍", "lead", "admin");
        release.Say(p.At(11, 16, 25), "manager", "很好，这组数据放进发布说明。").Reply(chart);
        var safari = release.Say(p.At(10, 11, 0), "xuming", "@lead 登录页在 Safari 上偶现白屏，复现步骤贴在缺陷单里了。").Mention("lead");
        release.Say(p.At(10, 11, 20), "lead", "定位到了，是 Safari 对动态导入的缓存问题，已经修复。").Reply(safari);
        release.Say(p.At(10, 11, 21), "xuming", "回归通过 ✅");
        release.Call(p.At(9, 18, 30), "manager", ChatCallMedia.Video, ChatCallEndReason.Completed, 1320, joined: ["lead", "chenjing", "liuyang", "jiangbo"], rejected: ["zhangwei"], missed: ["xuming"]);
        release.Say(p.At(9, 18, 55), "manager", "会议纪要：\n1. 周三 18:00 冻结代码\n2. 插件签名校验默认开启\n3. 回滚预案由蒋波牵头").Edit(5).Pin("manager");
        release.Say(p.At(8, 10, 15), "zhangwei", "前端生产构建的包体积比上次减少了 12%。").React("👏", "huangli", "manager");
        release.Say(p.At(8, 10, 16), "sunhao", "今晚的发布我请个假").Recall(1);
        release.Say(p.At(8, 10, 18), "sunhao", "发错群了，大家忽略。");
        release.Call(p.At(6, 20, 0), "jiangbo", ChatCallMedia.Screen, ChatCallEndReason.Completed, 840, joined: ["yuhang", "lead"], missed: ["sunhao"]);
        release.Say(p.At(6, 20, 16), "jiangbo", "发布流水线演示完了，回滚一键就能完成，录屏放到知识库了。");
        release.Forward(p.At(5, 10, 0), "manager", rdPair, cause, fix);
        release.Say(p.At(5, 10, 1), "manager", "SQL Server 的排查过程转给大家参考。");
        release.Say(p.At(3, 17, 0), "chenjing", "全量回归通过率 99.6%，剩下 3 条都是低优先级。");
        release.Say(p.At(2, 9, 0), "manager", "@所有人 明天 18:00 代码冻结，还没合的改动今天下班前提交。").MentionAll();
        release.Say(p.At(2, 9, 5), "lead", "后端已全部合入。");
        release.Say(p.At(2, 9, 6), "zhangwei", "前端也合完了。");
        release.Say(p.At(1, 20, 0), "yuhang", "灰度第一批 5 个租户已上线，监控正常。").React("🎉", "manager").React("👍", "admin");
        release.Say(p.Ago(120), "chenjing", "生产环境冒烟测试全部通过。");
        release.Say(p.Ago(118), "chenjing", "@manager 可以通知市场部准备发布公告了。").Mention("manager");
        release.Say(p.Ago(30), "huangli", "发布说明初稿放在文档中心了，大家帮忙看看有没有漏的。");

        // 兴趣群：免打扰、发广告被禁言、退群与一条消息多张图
        var club = p.Group("羽毛球俱乐部", "hejun", p.At(13, 12, 10), "tangmin", "wangfang", "lina", "sunhao", "xuming", "caixin", "hanbing", "luoqian", "zhengkai", "hr")
            .Admins("tangmin")
            .Describe("每周三晚上打球，新手老手都欢迎")
            .Muted("sunhao", "hr")
            .Silenced("hanbing")
            .Unread("hr", 4)
            .Unread("sunhao", 2);
        club.Say(p.At(13, 12, 12), "hejun", "羽毛球俱乐部成立啦！每周三晚上七点，园区体育馆 3 号场，欢迎报名。");
        club.Say(p.At(13, 12, 15), "wangfang", "报名 +1");
        var racket = club.Say(p.At(13, 12, 16), "lina", "我也来，需要自带球拍吗？");
        club.Say(p.At(13, 12, 20), "hejun", "俱乐部有公用球拍，自己的用着更顺手。").Reply(racket);
        club.Announce(p.At(12, 9, 0), "hejun", "每周三 19:00–21:00，园区体育馆 3 号场\n场地费 AA，每次 25 元，请假提前在群里说一声");
        club.Image(p.At(11, 21, 5), "hejun", photo, booking).React("❤️", "wangfang", "lina", "caixin").React("👍", "tangmin");
        club.Say(p.At(11, 21, 15), "tangmin", "今天打得太爽了，下周继续！");
        club.Say(p.At(9, 12, 30), "hanbing", "【限时优惠】专业羽毛球拍团购，私聊我拿内部价～");
        club.Say(p.At(9, 12, 35), "tangmin", "群里请不要发广告，先禁言一周哈。");
        club.Leave(p.At(8, 18, 0), "zhengkai");
        club.Say(p.At(7, 12, 0), "sunhao", "这周三加班，请个假。");
        club.Say(p.At(7, 12, 5), "hejun", "好的。");
        club.Say(p.At(6, 19, 0), "hejun", "今晚有人拼车去体育馆吗？");
        club.Say(p.At(4, 12, 20), "caixin", "下个月公司有内部友谊赛，咱们俱乐部组两队报名吧？");
        club.Say(p.At(4, 12, 40), "hejun", "好主意，@tangmin 统计一下报名。").Mention("tangmin");
        club.Say(p.At(4, 12, 45), "tangmin", "收到！想参加的接龙：\n1. 唐敏\n2. 王芳\n3. 蔡欣");
        club.Voice(p.At(3, 20, 0), "luoqian", longVoice);
        club.Say(p.Ago(200), "hejun", "本周三照常开场，新球已经到了。");

        // 全员群：全部演示人员，去掉已是群主的管理员与离职的；另有移出群与从没打开过的成员
        string[] everyone = [.. DemoRoster.People.Select(static person => person.UserName).Where(static name => name is not (DemoRoster.AdminUserName or "duwei"))];
        var company = p.Group("公司全员群", DemoRoster.AdminUserName, p.At(13, 8, 50), everyone)
            .Admins("hr", "yangqing")
            .Describe("公司级通知发布，日常沟通请用部门群")
            .Muted("lead", "sunhao", "zhangwei", "wuting", "hanbing")
            .NeverRead("fengyu")
            .Unread("admin", 2)
            .Unread("manager", 3)
            .Unread("lead", 5)
            .Unread("songtao", 3);
        company.Say(p.At(13, 9, 0), "admin", "大家早上好，全员群建好了，公司级的通知都在这里发布，日常沟通请用部门群。").React("👍", "manager", "yangqing", "songtao", "denghui");
        company.Announce(p.At(13, 9, 10), "yangqing", "全员群只用于公司级通知，请勿闲聊与发广告\n考勤、报销等问题请私聊对应负责人");
        company.Say(p.At(12, 17, 0), "yangqing", "@所有人 本周五下午三点在一楼大厅开全员大会，请大家准时参加。").MentionAll().React("👍", "admin", "manager", "lead", "huangli", "maxiaoyu", "songtao", "jiangbo");
        company.Say(p.At(11, 9, 0), "hr", "欢迎新同事赵磊加入研发中心前端组！").React("👏", "zhangwei", "wangfang", "lina", "caixin", "manager");
        company.Say(p.At(9, 12, 0), "yangqing", "本周五下午茶在三楼茶水间，欢迎大家来坐坐。");
        company.Remove(p.At(8, 9, 0), "hr", "linxue");
        company.Say(p.At(7, 18, 30), "jiangbo", "今晚 22:00 到 23:00 机房网络维护，期间内网可能短暂中断。");
        company.Say(p.At(6, 18, 0), "caixin", "年度体检开始报名了，报名入口在人事系统里，截止到下周五。");
        company.Say(p.At(5, 11, 30), "admin", "感谢研发中心的同事，6.0 正式版下周四发布，期间有客户反馈请第一时间同步给王建国。").React("🎉", "manager", "lead", "zhangwei", "liuyang", "chenjing", "huangli").React("💪", "songtao", "hejun");
        company.Say(p.At(4, 9, 0), "maxiaoyu", "下个月的行业展会需要各部门支持，具体分工在市场活动群里同步。");
        company.Say(p.At(2, 16, 0), "denghui", "提醒大家：本月报销请在 25 日前提交，逾期顺延到下个月。");
        company.Say(p.At(2, 17, 0), "caixin", "社保基数调整通知已发到各位邮箱，有疑问可以找人事部。");
        company.Say(p.Ago(240), "yangqing", "@所有人 下周起实行弹性上班，早上九点到十点之间打卡即可。").MentionAll();
        company.Say(p.Ago(150), "hr", "年会节目报名开始了，每个部门至少出一个节目，报名找蔡欣。");

        // 解散了的群：成员看不到，聊天审计里查得到
        var party = p.Group(DissolvedGroup, "yangqing", p.At(13, 15, 0), "hr", "caixin", "maxiaoyu", "lina", "tangmin");
        party.Say(p.At(13, 15, 5), "yangqing", "年会筹备小组成立，场地、节目、抽奖三块分别由马晓宇、李娜、唐敏牵头。");
        party.Say(p.At(12, 11, 0), "maxiaoyu", "场地订好了，市中心酒店的宴会厅，能容纳 200 人。").React("👍", "yangqing");
        party.Say(p.At(11, 10, 0), "lina", "年会主视觉初稿周三给出来。");
        party.Say(p.At(10, 16, 0), "yangqing", "公司决定年会和全员大会合并，筹备工作转到全员群统一安排，这个群先解散了，辛苦大家。");
        party.Dissolve(p.At(10, 16, 1), "yangqing");

        // 中途转让群主
        var delivery = p.Group("华东客户交付项目组", "songtao", p.At(9, 10, 0), "tangmin", "hanbing", "fengyu", "hejun", "huangli")
            .Admins("hejun")
            .NeverRead("fengyu");
        delivery.Say(p.At(9, 10, 5), "songtao", "华东区三家客户的上线交付，节点每周五对齐一次。");
        delivery.Say(p.At(9, 10, 20), "hejun", "客户那边的对接人我拉个清单发群里。");
        delivery.Transfer(p.At(7, 9, 30), "songtao", "tangmin");
        delivery.Say(p.At(7, 9, 31), "songtao", "后续交付由唐敏全权负责，群主转给她了，有事找她。");
        delivery.Say(p.At(7, 9, 40), "tangmin", "好的，这周五的对齐会照常。").React("👍", "songtao", "hejun");
        delivery.Say(p.At(3, 17, 30), "huangli", "客户提的三个需求已经排进下个版本。");

        var expo = p.Group("行业展会筹备", "maxiaoyu", p.At(11, 14, 0), "hejun", "luoqian", "guoqiang", "huangli", "zhengkai", "tangmin")
            .Admins("hejun")
            .Describe("下个月行业展会：展台、物料、邀约三条线");
        expo.Say(p.At(11, 14, 2), "maxiaoyu", "行业展会的筹备群，展台、物料、邀约三条线并行推进。");
        expo.Announce(p.At(11, 14, 10), "maxiaoyu", "展会时间：下月第二周周四至周六\n展台位置：A 馆 12 号\n物料截止：本月 25 日");
        expo.Say(p.At(11, 14, 30), "huangli", "产品演示的脚本我来写，重点讲多租户和在线聊天。");
        expo.Say(p.At(10, 10, 0), "luoqian", "邀约名单整理好了，第一轮邀请函已经发出去。");
        expo.File(p.At(10, 10, 1), "luoqian", invitations);
        expo.Say(p.At(10, 10, 30), "guoqiang", "华南这边能来 15 家左右。");
        var account = expo.Say(p.At(8, 15, 0), "zhengkai", "演示环境准备好了，账号密码发群里？");
        expo.Say(p.At(8, 15, 5), "huangli", "别发群里，私聊给负责演示的同事。").Reply(account);
        expo.Say(p.At(8, 15, 6), "zhengkai", "明白。");
        expo.Say(p.At(5, 9, 30), "maxiaoyu", "@所有人 本周五下午过一遍展台方案，请大家准时参加。").MentionAll();
        expo.Say(p.At(5, 9, 35), "hejun", "收到。");
        expo.Say(p.At(5, 9, 40), "tangmin", "收到，我把客户案例的海报也带上。");
        expo.Call(p.At(5, 15, 0), "maxiaoyu", ChatCallMedia.Video, ChatCallEndReason.Completed, 2100, joined: ["hejun", "luoqian", "huangli"], rejected: ["guoqiang"], missed: ["zhengkai", "tangmin"]);
        expo.Say(p.At(5, 15, 40), "maxiaoyu", "方案定了，物料周三前下单。").React("👍", "hejun", "luoqian");
        expo.Say(p.Ago(260), "luoqian", "第二轮邀请函发出去了，已经有 23 家确认参加。");

        // 部门群：成员取部门现有的归属，这里只设状态与写消息
        var rd = p.Department("rd", p.At(12, 8, 50)).Pinned("manager").Unread("manager", 2);
        rd.Say(p.At(12, 9, 0), "manager", "本周研发中心周会改到周五下午三点，地点三楼会议室。");
        rd.Say(p.At(12, 9, 10), "huangli", "产品这边会带下个版本的需求初稿过来。");
        rd.Say(p.At(9, 14, 0), "lead", "代码评审规范更新了：每个合并请求至少要一位后端、一位前端评审。").Pin("manager");
        rd.Call(p.At(5, 15, 30), "manager", ChatCallMedia.Voice, ChatCallEndReason.Interrupted, 186, joined: ["lead"], missed: ["huangli"]);
        rd.Say(p.At(5, 15, 40), "manager", "刚才网络断了。结论是周五前把下个版本的排期定下来。");
        rd.Say(p.Ago(300), "huangli", "下个版本的需求初稿发到大家邮箱了，有空看看。");
        rd.Say(p.Ago(100), "lead", "评审会订了周五上午十点的会议室。");

        var frontend = p.Department("rd-fe", p.At(11, 9, 50));
        frontend.Say(p.At(11, 10, 0), "zhangwei", "这周开始新页面统一用 SchemaPage，老页面逐步迁移。");
        var howTo = frontend.Say(p.At(11, 10, 5), "zhaolei", "张哥，SchemaPage 的分页适配我还不太熟，有文档吗？");
        frontend.Say(p.At(11, 10, 8), "zhangwei", "看前端开发规范里 SchemaPage 那一节，有完整示例。").Reply(howTo);
        frontend.Image(p.At(8, 15, 0), "lina", design).React("👍", "zhangwei", "wangfang");
        frontend.Say(p.At(8, 15, 10), "wangfang", "暗色模式下卡片的描边有点淡，我调一下。");
        frontend.Say(p.At(6, 10, 0), "wangfang", "组件库升级后表格的列宽有点问题，我给组件库提个缺陷。");
        frontend.Say(p.At(6, 10, 10), "zhangwei", "好，组件库的问题回组件库修，我们这边不写兼容。");
        frontend.Say(p.At(6, 10, 12), "lina", "收到。");
        frontend.Call(p.At(4, 16, 0), "zhangwei", ChatCallMedia.Screen, ChatCallEndReason.Completed, 1500, joined: ["wangfang", "lina"], rejected: ["zhaolei"]);
        frontend.Say(p.At(4, 16, 30), "zhangwei", "刚才共享讲了组件库的令牌体系，没来的同学看录屏。");
        frontend.Say(p.At(1, 11, 0), "zhaolei", "我的第一个合并请求合进去了 🎉").React("👏", "zhangwei").React("🎉", "wangfang").React("👍", "lina");

        var backend = p.Department("rd-be", p.At(10, 9, 20)).Muted("zhoujie");
        backend.Say(p.At(10, 9, 30), "liuyang", "接口返回统一走 Result，失败是值，别再抛业务异常了。");
        backend.File(p.At(10, 9, 31), "liuyang", resultSample).Pin("liuyang");
        backend.Say(p.At(10, 9, 40), "wuting", "明白，我把用户模块的几个接口改一下。");
        backend.Say(p.At(9, 10, 0), "sunhao", "订单查询加了分页，接口文档已经更新。");
        backend.Say(p.At(9, 10, 5), "liuyang", "好的。");
        backend.Say(p.At(7, 14, 0), "zhoujie", "这周我请假，有事电话联系。");
        backend.Say(p.At(5, 9, 0), "wuting", "下周的值班表排好了，放在知识库。");
        backend.Call(p.At(3, 22, 30), "yuhang", ChatCallMedia.Voice, ChatCallEndReason.Missed, missed: ["liuyang", "sunhao", "wuting"]);
        backend.Say(p.At(3, 22, 32), "yuhang", "数据库主从延迟告警，我已经处理了，明早复盘。");
        backend.Say(p.At(2, 10, 0), "liuyang", "@yuhang 复盘文档发一下。").Mention("yuhang");
        backend.Say(p.At(2, 10, 30), "yuhang", "已经发到知识库了。");

        var qa = p.Department("rd-qa", p.At(6, 8, 50));
        qa.Say(p.At(6, 9, 0), "chenjing", "本周回归重点：多库切换、插件安装、租户开通。");
        qa.Say(p.At(6, 9, 5), "xuming", "收到，SQL Server 的用例我来跑。");
        qa.Say(p.At(3, 18, 40), "xuming", "SQL Server 全量跑完了，41 分钟，全部通过。").React("👍", "chenjing");

        var people = p.Department("hr", p.At(12, 9, 50)).Pinned("hr").Unread("hr", 1);
        people.Say(p.At(12, 10, 0), "yangqing", "年终评优下周启动，雅琴先把评分模板准备好。");
        people.Say(p.At(12, 10, 5), "hr", "好的，沿用去年的评分表吗？");
        people.Say(p.At(12, 10, 10), "yangqing", "评分维度加一项「协作」，其他不变。");
        people.Say(p.At(5, 14, 0), "caixin", "新人入职材料清单更新了，放在部门共享盘。");
        people.Say(p.Ago(70), "yangqing", "@hr 评分模板今天能给我吗？").Mention("hr");

        var sales = p.Department("sales", p.At(9, 8, 50)).NeverRead("fengyu");
        sales.Say(p.At(9, 9, 0), "songtao", "季度冲刺最后一个月，每天下班前在群里报一下当天的拜访情况。");
        sales.Say(p.At(9, 18, 0), "tangmin", "今日拜访 3 家，签约 1 家。");
        sales.Say(p.At(9, 18, 5), "hanbing", "今日拜访 2 家，1 家进入报价阶段。");
        sales.Call(p.At(6, 9, 30), "songtao", ChatCallMedia.Voice, ChatCallEndReason.Completed, 720, joined: ["tangmin", "hanbing"], missed: ["fengyu"]);
        sales.Say(p.At(1, 18, 0), "tangmin", "今日拜访 4 家，签约 2 家 💪").React("👍", "songtao");

        var ops = p.Department("ops", p.At(11, 8, 20));
        ops.Say(p.At(11, 8, 30), "jiangbo", "本周值班：周一到周三余航，周四到周日我。");
        ops.Say(p.At(11, 8, 32), "yuhang", "收到。");
        ops.Say(p.At(8, 9, 0), "jiangbo", "备份策略改成每天两次全量，保留 30 天。");
        ops.Say(p.At(8, 9, 5), "yuhang", "已经改好了。");
        ops.Say(p.At(4, 23, 10), "yuhang", "凌晨的磁盘告警已经清理，备份正常。").React("👍", "jiangbo");
    }

    /// <summary>
    /// 平台一侧的聊天
    /// </summary>
    /// <param name="p">剧本，会话依次追加进去</param>
    public static void Platform(DemoChatPlan p)
    {
        // 平台一侧只有平台人员：两段单聊，一个值班群（有人被移出群）；没有部门，也就没有部门群
        var dashboard = DemoChatFiles.Dashboard();
        var inspection = DemoChatFiles.Text("租户巡检报告.csv", "text/csv", Inspection);

        var ops = p.Single("superadmin", "platform.ops").Pinned("superadmin").Unread("superadmin", 1);
        ops.Say(p.At(6, 10, 0), "platform.ops", "试用客户的租户五天后到期，要不要提前发续费提醒？");
        ops.Say(p.At(6, 10, 12), "superadmin", "发，顺便把基础版和专业版的差异附上。");
        ops.Say(p.At(3, 22, 40), "platform.ops", "夜间巡检发现一个独立库租户的连接数偏高，已经扩了连接池。");
        ops.Call(p.At(3, 22, 45), "superadmin", ChatCallMedia.Voice, ChatCallEndReason.Completed, 240);
        ops.Say(p.Ago(80), "platform.ops", "今天的巡检报告发到值班群了。");

        var support = p.Single("superadmin", "platform.support");
        support.Say(p.At(8, 15, 20), "platform.support", "连锁零售集团因为欠费暂停了服务，客户问续费后数据还在不在。");
        support.Say(p.At(8, 15, 30), "superadmin", "数据都保留着，续费后恢复服务即可，不用重新导入。");
        support.Say(p.At(8, 15, 31), "platform.support", "好的，我这样回复客户。").React("👍", "superadmin");
        support.Call(p.At(2, 11, 0), "platform.support", ChatCallMedia.Video, ChatCallEndReason.Rejected);
        support.Say(p.At(2, 11, 1), "superadmin", "在开会，晚点回你。");

        var duty = p.Group("平台值班群", "superadmin", p.At(12, 9, 0), "platform.ops", "platform.support", "platform.audit", "platform.dev")
            .Admins("platform.ops")
            .Describe("平台运维值班与客户问题升级")
            .Pinned("superadmin")
            .Unread("superadmin", 2);
        duty.Say(p.At(12, 9, 5), "superadmin", "平台值班群建好了，告警和客户升级的问题都在这里同步。");
        duty.Announce(p.At(12, 9, 10), "superadmin", "值班顺序：平台运维、客户支持、超级管理员\n严重告警 10 分钟内必须响应");
        duty.Image(p.At(10, 9, 30), "platform.ops", dashboard).React("👍", "superadmin");
        duty.Say(p.At(10, 9, 31), "platform.ops", "上周的监控大盘截图，整体平稳。");
        duty.Remove(p.At(9, 18, 0), "superadmin", "platform.dev");
        duty.Say(p.At(9, 18, 2), "superadmin", "外包合同到期，开发账号已停用，相关权限也一并收回了。");
        duty.Call(p.At(5, 14, 0), "platform.ops", ChatCallMedia.Voice, ChatCallEndReason.Completed, 600, joined: ["superadmin", "platform.support"], missed: ["platform.audit"]);
        duty.Say(p.At(4, 10, 0), "platform.audit", "本月的操作审计抽查完了，没发现异常。");
        duty.File(p.Ago(85), "platform.ops", inspection);
        duty.Say(p.Ago(84), "platform.ops", "今天的租户巡检报告，有两个租户的存储用量超过了 80%。");
    }
}
