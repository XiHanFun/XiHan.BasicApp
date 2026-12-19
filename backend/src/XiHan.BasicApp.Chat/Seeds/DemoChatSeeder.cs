// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Chat.Domain.Services;
using XiHan.BasicApp.Chat.Operations.ChatCalls;
using XiHan.BasicApp.Chat.Operations.ChatMessages;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Files;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Seeds;

/// <summary>
/// 演示聊天种子
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 40 + 5（排在演示组织、演示角色与演示通知之后），<c>BasicApp:Seed:EnableDemoData</c> 打开才写
/// 演示租户 <c>demo</c> 里写单聊、群聊（项目群、兴趣群、全员群、转让过群主的群、解散了的群）与部门群，平台一侧写平台人员的单聊与值班群；
/// 消息覆盖文本、代码、提及、回复、回应、置顶、编辑、撤回、群公告与成员变动提示、图片、文件、语音与合并转发，通话覆盖语音、视频与屏幕共享的各种结束原因
/// 附件是当场生成的小文件，经 Files 的附件契约真实上传；时间以当前时间往前推、集中在最近两周的工作时间，通话都已结束（不留给收尾作业）
/// 直接按库写行（消息带过去的时间）：成员的已读位置与未读数、会话的最后一条与预览、成员数都按剧本算好，与服务写出来的一致
/// 只首写：单聊按两个人、群聊按群名、部门群按部门判断写过没有（含解散了的）；剧本里的人或部门不在（运营改了）即跳过那个会话
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
public sealed class DemoChatSeeder(ITenantScopeRunner runner, SeedOptions options, TimeProvider clock) : ISeeder
{
    private const string Locale = "zh-CN";

    /// <summary>
    /// 合并转发的正文序列化（与服务同法：不转义非 ASCII 字符）
    /// </summary>
    private static readonly ChatJsonContext _recordJson = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <inheritdoc />
    public string Name => "chat.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 4) + 5;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 两侧各是另起的一次调用，这次调用自己不开事务，免得与它们抢同一个库的写锁（SQLite）
        var now = clock.GetUtcNow();
        var tenant = await runner.RunAsync(DemoRoster.TenantId, ctx => WriteAsync(ctx, now, DemoChatContent.Tenant), context.CancellationToken).ConfigureAwait(false);
        return tenant.IsFailure
            ? tenant
            : await runner.RunAsync(TenantIds.Platform, ctx => WriteAsync(ctx, now, DemoChatContent.Platform), context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 在一侧写下剧本里还没有的会话
    /// </summary>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="now">种子执行的时间，剧本由它往前推</param>
    /// <param name="script">往剧本里填内容</param>
    /// <returns>附件上传失败即返回那个失败</returns>
    private static async ValueTask<Result> WriteAsync(InvocationContext context, DateTimeOffset now, Action<DemoChatPlan> script)
    {
        // 先填好剧本，排出每条消息的时间
        var plan = new DemoChatPlan(now);
        script(plan);
        foreach (var conversation in plan.Conversations)
        {
            conversation.Schedule();
        }

        var cancellationToken = context.CancellationToken;
        var side = SideRows.SideOf(context);
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        // 取这一侧的用户与全部会话（连解散了的），用来对上人、判断写过没有
        var users = (await unitOfWork.ConnectionFor(typeof(SysUser)).Queryable<SysUser>()
                .Where(u => u.HomeTenantId == side && !u.IsDeleted)
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(static u => u.UserName, StringComparer.Ordinal);
        var existing = await unitOfWork.ConnectionFor(typeof(SysChatConversation)).Queryable<SysChatConversation>()
            .Where(c => c.TenantId == side)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        // 有部门群才查部门与归属
        var departments = plan.Conversations.Any(static c => c.Type == ChatConversationType.Department)
            ? await DepartmentsAsync(unitOfWork, side, users, cancellationToken).ConfigureAwait(false)
            : new();

        // 挑出要写的会话：写过的、人或部门不在的都跳过
        List<Pending> pending = [];
        foreach (var conversation in plan.Conversations)
        {
            if (PendingOf(conversation, users, existing, departments) is { } item)
            {
                pending.Add(item);
            }
        }

        if (pending.Count == 0)
        {
            return Result.Success();
        }

        // 附件先传：消息行里要带文件主键
        var uploaded = await UploadAsync(context, pending).ConfigureAwait(false);
        if (!uploaded.TryGetValue(out var attachments))
        {
            return uploaded.Error!;
        }

        // 全部换成行，再一次写入
        var writer = new Writer(side, now, users, attachments, context.Services.GetRequiredService<IIdGenerator<Guid>>(), context.Services.GetRequiredService<IMessageLocalizer>());
        foreach (var item in pending)
        {
            writer.Add(item);
        }

        await writer.SaveAsync(unitOfWork, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 部门编码对应的部门与成员
    /// </summary>
    /// <param name="unitOfWork">工作单元</param>
    /// <param name="side">侧</param>
    /// <param name="users">这一侧的用户，按登录名索引</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按部门编码索引，成员是登录名</returns>
    private static async Task<Dictionary<string, (SysDepartment Department, List<string> Members)>> DepartmentsAsync(SqlSugarUnitOfWork unitOfWork, string side, Dictionary<string, SysUser> users, CancellationToken cancellationToken)
    {
        var departments = await unitOfWork.ConnectionFor(typeof(SysDepartment)).Queryable<SysDepartment>()
            .Where(d => d.TenantId == side && !d.IsDeleted)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var memberships = await unitOfWork.ConnectionFor(typeof(SysUserDepartment)).Queryable<SysUserDepartment>()
            .Where(m => m.TenantId == side && !m.IsDeleted)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var names = users.Values.ToDictionary(static u => u.Id, static u => u.UserName);
        return departments.ToDictionary(
            static d => d.Code,
            d => (d, memberships.Where(m => m.DepartmentId == d.Id && names.ContainsKey(m.UserId)).Select(m => names[m.UserId]).Distinct(StringComparer.Ordinal).ToList()),
            StringComparer.Ordinal);
    }

    /// <summary>
    /// 要写的会话（写过的、人或部门不在的为空）
    /// </summary>
    /// <param name="script">会话剧本</param>
    /// <param name="users">这一侧的用户，按登录名索引</param>
    /// <param name="existing">这一侧已有的会话，含已解散的</param>
    /// <param name="departments">部门与成员，按部门编码索引</param>
    /// <returns>要写的会话，不用写为空</returns>
    private static Pending? PendingOf(DemoChatScript script, Dictionary<string, SysUser> users, List<SysChatConversation> existing, Dictionary<string, (SysDepartment Department, List<string> Members)> departments)
    {
        // 涉及的人（含被转发消息的发送人）少一个，整个会话就不写
        var people = script.People().Concat(script.Entries.SelectMany(static e => e.RecordItems).Select(static i => i.Sender!)).ToList();
        if (people.Any(name => !users.ContainsKey(name)))
        {
            return null;
        }

        switch (script.Type)
        {
            // 单聊按两个人判断写过没有
            case ChatConversationType.Single:
            {
                var pair = script.Members.Keys.Select(name => users[name].Id).ToList();
                var pairKey = ChatRules.PairKeyOf(pair[0], pair[1]);
                return existing.Exists(c => c.Type == ChatConversationType.Single && c.PairKey == pairKey)
                    ? null
                    : new Pending(script, [.. script.Members.Keys], script.Name, null, pairKey, null);
            }
            case ChatConversationType.Department:
            {
                // 部门不在、部门群已经有了，或剧本里的人不在这个部门，都不写
                if (!departments.TryGetValue(script.DepartmentCode!, out var department)
                    || existing.Exists(c => c.Type == ChatConversationType.Department && c.DepartmentId == department.Department.Id)
                    || people.Any(name => !department.Members.Contains(name, StringComparer.Ordinal)))
                {
                    return null;
                }

                // 部门群的群主就是部门负责人，他不在部门里就没有群主
                var leader = department.Members.Find(name => users[name].Id == department.Department.LeaderUserId);
                return new Pending(script, department.Members, department.Department.Name, department.Department.Id, null, leader);
            }
            // 群聊按群名判断写过没有
            default:
                return existing.Exists(c => c.Type == script.Type && c.Name == script.Name)
                    ? null
                    : new Pending(script, [.. script.Members.Keys], script.Name, null, null, script.Owner);
        }
    }

    /// <summary>
    /// 上传要写的会话用到的附件
    /// </summary>
    /// <remarks>
    /// 没装附件服务时不上传，带附件的消息随之不写
    /// </remarks>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="pending">要写的会话</param>
    /// <returns>每份附件上传后的信息；有一份上传失败即失败</returns>
    private static async Task<Result<Dictionary<DemoChatAsset, ChatMessageAttachment>>> UploadAsync(InvocationContext context, List<Pending> pending)
    {
        // 按引用认附件：同一份在几处用也只传一次
        var uploaded = new Dictionary<DemoChatAsset, ChatMessageAttachment>(ReferenceEqualityComparer.Instance);
        if (context.Services.GetService<IAttachmentFiles>() is not { } files)
        {
            return uploaded;
        }

        // 收齐消息自己的附件与合并转发里每一条的附件
        var assets = pending
            .SelectMany(static p => p.Script.Entries)
            .SelectMany(static e => e.Assets.Concat(e.RecordItems.SelectMany(static i => i.Assets)))
            .Distinct();
        foreach (var asset in assets)
        {
            using var content = new MemoryStream(asset.Content, writable: false);
            var file = await files.UploadAsync(context, ChatRules.AttachmentSource, content, asset.FileName, asset.ContentType).ConfigureAwait(false);
            if (!file.TryGetValue(out var stored))
            {
                return file.Error!;
            }

            uploaded[asset] = new ChatMessageAttachment(stored.Id, stored.Name, stored.Size, asset.DurationSeconds);
        }

        return uploaded;
    }

    /// <summary>
    /// 一个要写的会话
    /// </summary>
    /// <param name="Script">剧本</param>
    /// <param name="Members">成员的登录名，部门群取部门现有的归属</param>
    /// <param name="Name">会话名，单聊为空</param>
    /// <param name="DepartmentId">部门群的部门，其余为空</param>
    /// <param name="PairKey">单聊的唯一键，其余为空</param>
    /// <param name="Owner">群主的登录名，部门群取部门负责人，单聊为空</param>
    private sealed record Pending(DemoChatScript Script, List<string> Members, string? Name, Guid? DepartmentId, string? PairKey, string? Owner);

    /// <summary>
    /// 把剧本换成行并批量写入
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="now">种子执行的时间，推算的时间不超过它</param>
    /// <param name="users">这一侧的用户，按登录名索引</param>
    /// <param name="attachments">已上传的附件</param>
    /// <param name="ids">标识生成器</param>
    /// <param name="localizer">文案</param>
    private sealed class Writer(string side, DateTimeOffset now, Dictionary<string, SysUser> users, Dictionary<DemoChatAsset, ChatMessageAttachment> attachments, IIdGenerator<Guid> ids, IMessageLocalizer localizer)
    {
        private readonly List<SysChatConversation> _conversations = [];
        private readonly List<SysChatConversationMember> _members = [];
        private readonly List<SysChatMessage> _messages = [];
        private readonly List<SysChatMessageReaction> _reactions = [];
        private readonly List<SysChatCall> _calls = [];
        private readonly List<SysChatCallParticipant> _participants = [];

        /// <summary>
        /// 把一个会话换成各表的行，先攒着
        /// </summary>
        /// <param name="pending">要写的会话</param>
        public void Add(Pending pending)
        {
            var script = pending.Script;
            // 附件没传上的消息不写，序号按实际写的连续编
            var entries = script.Entries.Where(Writable).ToList();
            var conversation = new SysChatConversation
            {
                Id = ids.NewId(),
                TenantId = side,
                Type = script.Type,
                Name = pending.Name,
                PairKey = pending.PairKey,
                DepartmentId = pending.DepartmentId,
                OwnerUserId = pending.Owner is { } owner ? users[owner].Id : null,
                Announcement = script.Announcement,
                Description = script.Description,
                CreatedAt = script.CreatedAt,
                ConcurrencyStamp = Stamp(),
            };

            // 逐条换成消息行；后面的回复要引用前面的，所以边换边记
            var written = new Dictionary<DemoChatEntry, SysChatMessage>();
            foreach (var entry in entries)
            {
                var message = MessageOf(conversation.Id, written.Count + 1, entry, written);
                written[entry] = message;
                _messages.Add(message);
                AddReactions(conversation.Id, message, entry);
                if (entry.Call is { } call)
                {
                    AddCall(conversation.Id, message, entry.Sender!, call);
                }
            }

            // 会话列表上的最后一条与预览，取自最后一条消息
            var last = entries[^1];
            var lastMessage = written[last];
            conversation.LastSeq = lastMessage.Seq;
            conversation.LastMessageId = lastMessage.Id;
            conversation.LastMessageAt = lastMessage.CreatedAt;
            conversation.LastMessagePreview = ChatRules.Truncate(PreviewOf(last, lastMessage), ChatRules.MaxPreviewLength);
            conversation.ModifiedAt = lastMessage.CreatedAt;
            // 解散了的群：会话按解散时间软删除
            if (script.Dissolved is { } dissolved)
            {
                conversation.IsDeleted = true;
                conversation.DeletedAt = dissolved.Time;
            }

            // 成员行：部门群里剧本没提到的人按缺省状态，离开了的不计入人数
            var seqOf = written.ToDictionary(static p => p.Key, static p => (int)p.Value.Seq);
            var active = 0;
            foreach (var userName in pending.Members)
            {
                var state = script.Members.GetValueOrDefault(userName) ?? new DemoChatMember(userName);
                active += state.LeftBy is null ? 1 : 0;
                _members.Add(MemberOf(conversation, script, state, entries, written, seqOf));
            }

            conversation.MemberCount = active;
            _conversations.Add(conversation);
        }

        /// <summary>
        /// 把攒下的行按表批量写入
        /// </summary>
        /// <remarks>
        /// 写之前先开事务，中途失败即整批回滚
        /// </remarks>
        /// <param name="unitOfWork">工作单元</param>
        /// <param name="cancellationToken">取消令牌</param>
        public async Task SaveAsync(SqlSugarUnitOfWork unitOfWork, CancellationToken cancellationToken)
        {
            await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
            await InsertAsync(unitOfWork, _conversations, cancellationToken).ConfigureAwait(false);
            await InsertAsync(unitOfWork, _members, cancellationToken).ConfigureAwait(false);
            await InsertAsync(unitOfWork, _messages, cancellationToken).ConfigureAwait(false);
            await InsertAsync(unitOfWork, _reactions, cancellationToken).ConfigureAwait(false);
            await InsertAsync(unitOfWork, _calls, cancellationToken).ConfigureAwait(false);
            await InsertAsync(unitOfWork, _participants, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 把同一张表的行分批写入，每批 500 行
        /// </summary>
        /// <param name="unitOfWork">工作单元</param>
        /// <param name="rows">行</param>
        /// <param name="cancellationToken">取消令牌</param>
        private static async Task InsertAsync<T>(SqlSugarUnitOfWork unitOfWork, List<T> rows, CancellationToken cancellationToken)
            where T : class, new()
        {
            foreach (var chunk in rows.Chunk(500))
            {
                await unitOfWork.ConnectionFor(typeof(T)).Insertable(chunk.ToList()).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// 新的并发戳
        /// </summary>
        /// <returns>不带连字符的 GUID</returns>
        private static string Stamp() => Guid.NewGuid().ToString("N");

        /// <summary>
        /// 把时间截到现在
        /// </summary>
        /// <remarks>
        /// 编辑、置顶、回应、已读等时间由消息时间往后推，离现在近的会推到将来
        /// </remarks>
        /// <param name="at">推算出来的时间</param>
        /// <returns>不晚于种子执行时间的时间</returns>
        private DateTimeOffset Cap(DateTimeOffset at) => at < now ? at : now;

        /// <summary>
        /// 附件都传上了的才写（合并转发看里面的每一条）
        /// </summary>
        /// <param name="entry">剧本里的消息</param>
        /// <returns>附件齐全、可以写为真</returns>
        private bool Writable(DemoChatEntry entry)
            => entry.Assets.Concat(entry.RecordItems.SelectMany(static i => i.Assets)).All(attachments.ContainsKey);

        /// <summary>
        /// 把剧本里的一条消息换成消息行
        /// </summary>
        /// <param name="conversationId">会话</param>
        /// <param name="seq">会话内序号</param>
        /// <param name="entry">剧本里的消息</param>
        /// <param name="written">前面已经换好的消息，回复从里面找原消息</param>
        /// <returns>消息行</returns>
        private SysChatMessage MessageOf(Guid conversationId, long seq, DemoChatEntry entry, Dictionary<DemoChatEntry, SysChatMessage> written)
        {
            var message = new SysChatMessage
            {
                Id = ids.NewId(),
                TenantId = side,
                ConversationId = conversationId,
                Seq = seq,
                SenderUserId = entry.Sender is { } sender ? users[sender].Id : null,
                SenderName = entry.Sender,
                Type = entry.Type,
                CreatedAt = entry.Time,
                ConcurrencyStamp = Stamp(),
            };

            // 先出正文再写附件：合并转发出正文时会把里面每一条的附件补进 files
            List<ChatMessageAttachment> files = [.. entry.Assets.Select(asset => attachments[asset])];
            message.Content = entry.Type switch
            {
                ChatMessageType.System => entry.IsAnnouncement ? entry.Content : SystemText(entry),
                ChatMessageType.Record => RecordOf(entry, files),
                // 通话记录的正文要有通话的主键，留给 AddCall 填
                ChatMessageType.Call => null,
                _ => entry.Content,
            };
            message.Attachments = ChatAttachmentsJson.Serialize(files);
            // 回复：带上原消息的主键与摘要，原消息没写成就不带
            if (entry.ReplyTo is { } original && written.TryGetValue(original, out var replied))
            {
                message.ReplyToMessageId = replied.Id;
                message.ReplyPreview = ChatRules.Truncate($"{replied.SenderName}: {BodyOf(original, replied)}", ChatRules.MaxReplyPreviewLength);
            }

            message.MentionedUserIds = ChatAttachmentsJson.MentionsText([.. entry.Mentions.Select(name => users[name].Id)]);
            message.MentionAll = entry.MentionsAll;
            // 编辑、置顶与撤回的时间都由发出时间往后推，不晚于现在
            if (entry.EditedAfter is { } edited)
            {
                message.EditedAt = Cap(entry.Time.AddMinutes(edited));
            }

            if (entry.PinnedBy is { } pinner)
            {
                message.IsPinned = true;
                message.PinnedByUserId = users[pinner].Id;
                message.PinnedAt = Cap(entry.Time.AddMinutes(12));
            }

            // 撤回的清空正文、保留附件，与服务的撤回一致
            if (entry.RecalledAfter is { } recalled)
            {
                message.IsRecalled = true;
                message.RecalledAt = Cap(entry.Time.AddMinutes(recalled));
                message.Content = null;
            }

            return message;
        }

        /// <summary>
        /// 把一条消息的表情回应换成行
        /// </summary>
        /// <param name="conversationId">会话</param>
        /// <param name="message">消息行</param>
        /// <param name="entry">剧本里的消息</param>
        private void AddReactions(Guid conversationId, SysChatMessage message, DemoChatEntry entry)
        {
            // 每个回应比上一个晚一分钟，先后与剧本一致
            for (var i = 0; i < entry.Reactions.Count; i++)
            {
                var (userName, emoji) = entry.Reactions[i];
                _reactions.Add(new SysChatMessageReaction
                {
                    Id = ids.NewId(),
                    TenantId = side,
                    ConversationId = conversationId,
                    MessageId = message.Id,
                    UserId = users[userName].Id,
                    UserName = userName,
                    Emoji = emoji,
                    CreatedAt = Cap(message.CreatedAt.AddMinutes(1 + i)),
                    ConcurrencyStamp = Stamp(),
                });
            }
        }

        /// <summary>
        /// 通话、参与者与通话记录消息的正文
        /// </summary>
        /// <remarks>
        /// 与结束通话同法：发起人与接通过的人离开，拒接的保持拒接，没接到的记为未接
        /// </remarks>
        /// <param name="conversationId">会话</param>
        /// <param name="message">通话记录的消息行，正文由这里填</param>
        /// <param name="initiator">发起人的登录名</param>
        /// <param name="script">剧本里的通话</param>
        private void AddCall(Guid conversationId, SysChatMessage message, string initiator, DemoChatCall script)
        {
            var call = new SysChatCall
            {
                Id = ids.NewId(),
                TenantId = side,
                ConversationId = conversationId,
                InitiatorUserId = users[initiator].Id,
                Media = script.Media,
                Status = ChatCallStatus.Ended,
                EndReason = script.Reason,
                RingExpiresAt = script.StartedAt.AddSeconds(ChatPolicy.DefaultCallRingSeconds),
                AnsweredAt = script.AnsweredAt,
                EndedAt = script.EndedAt,
                MessageId = message.Id,
                CreatedAt = script.StartedAt,
                ModifiedAt = script.EndedAt,
                ConcurrencyStamp = Stamp(),
            };
            _calls.Add(call);
            // 发起人从发起就在，接通过的人从接通起每隔 3 秒加入一个
            Participant(call, initiator, ChatCallParticipantStatus.Left, script.StartedAt);
            for (var i = 0; i < script.Joined.Length; i++)
            {
                Participant(call, script.Joined[i], ChatCallParticipantStatus.Left, script.AnsweredAt!.Value.AddSeconds(i * 3));
            }

            // 拒接与没接到的没有加入时间
            foreach (var userName in script.Rejected)
            {
                Participant(call, userName, ChatCallParticipantStatus.Rejected, null);
            }

            foreach (var userName in script.Missed)
            {
                Participant(call, userName, ChatCallParticipantStatus.Missed, null);
            }

            // 通话记录是这条消息的正文（JSON），没接到的人也记在里面
            var record = new ChatCallRecord(call.Id, script.Media, script.Reason, script.DurationSeconds, [.. script.Missed.Select(name => users[name].Id)]);
            message.Content = JsonSerializer.Serialize(record, ChatJsonContext.Default.ChatCallRecord);
        }

        /// <summary>
        /// 加一行通话参与者
        /// </summary>
        /// <param name="call">通话</param>
        /// <param name="userName">登录名</param>
        /// <param name="status">结束时的状态</param>
        /// <param name="joinedAt">加入时间，没加入过为空</param>
        private void Participant(SysChatCall call, string userName, ChatCallParticipantStatus status, DateTimeOffset? joinedAt)
            => _participants.Add(new SysChatCallParticipant
            {
                Id = ids.NewId(),
                TenantId = side,
                CallId = call.Id,
                UserId = users[userName].Id,
                Status = status,
                JoinedAt = joinedAt,
                LeftAt = joinedAt is null ? null : call.EndedAt,
                CreatedAt = call.CreatedAt,
                ModifiedAt = call.EndedAt,
                ConcurrencyStamp = Stamp(),
            });

        /// <summary>
        /// 成员行：已读位置按剧本里的未读条数从最后往前推
        /// </summary>
        /// <remarks>
        /// 用户发的内容对别人各算一条未读，没接到的通话对没接到的人算一条，提示不算；自己发过的那条之前都算读过
        /// </remarks>
        /// <param name="conversation">会话行，最后序号已填好</param>
        /// <param name="script">会话剧本</param>
        /// <param name="state">剧本里这个成员的状态</param>
        /// <param name="entries">写了的消息，按先后</param>
        /// <param name="written">剧本消息对应的消息行</param>
        /// <param name="seqOf">剧本消息对应的序号，从 1 起</param>
        /// <returns>成员行，离开了或群已解散的带删除时间</returns>
        private SysChatConversationMember MemberOf(SysChatConversation conversation, DemoChatScript script, DemoChatMember state, List<DemoChatEntry> entries, Dictionary<DemoChatEntry, SysChatMessage> written, Dictionary<DemoChatEntry, int> seqOf)
        {
            var userName = state.UserName;
            // joined 是入群之前有几条，end 是离开之前有几条，read 是读到第几条；先当作全读了
            var joined = state.InvitedBy is { } invite ? seqOf[invite] - 1 : 0;
            var end = state.LeftBy is { } left ? seqOf[left] - 1 : entries.Count;
            var read = end;
            // 剧本给了未读条数：从最后往前退，退够了、退到入群那条，或碰到自己发的就停
            if (state.Unread is { } wanted)
            {
                var counted = 0;
                while (read > joined && counted < wanted)
                {
                    var entry = entries[read - 1];
                    if (entry.Type is not (ChatMessageType.System or ChatMessageType.Call) && string.Equals(entry.Sender, userName, StringComparison.Ordinal))
                    {
                        break;
                    }

                    counted += entry.CountsFor(userName) ? 1 : 0;
                    read--;
                }

                // 退到头即从没读过，不留已读位置
                read = read <= joined ? 0 : read;
            }

            // 未读数由已读位置（不早于入群）数到离开为止，与上面退过的一致
            var from = Math.Max(read, joined);
            var unread = entries.Skip(from).Take(end - from).Count(e => e.CountsFor(userName));
            var lastRead = read > 0 ? written[entries[read - 1]] : null;
            // 中途入群的从入群提示算起；退群、被移出与解散的成员行都是已删除
            var joinedAt = state.InvitedBy is { } by ? by.Time : script.CreatedAt;
            var deletedAt = state.LeftBy?.Time ?? script.Dissolved?.Time;
            return new SysChatConversationMember
            {
                Id = ids.NewId(),
                TenantId = side,
                ConversationId = conversation.Id,
                UserId = users[userName].Id,
                // 部门群的剧本不写角色，只有群主与普通成员
                Role = script.Type is ChatConversationType.Group ? state.Role : users[userName].Id == conversation.OwnerUserId ? ChatMemberRole.Owner : ChatMemberRole.Member,
                UnreadCount = unread,
                LastReadMessageId = lastRead?.Id,
                LastReadSeq = lastRead?.Seq ?? 0,
                LastReadAt = lastRead is null ? null : Cap(lastRead.CreatedAt.AddMinutes(3)),
                IsMuted = state.IsMuted,
                IsPinned = state.IsPinned,
                HiddenUpToSeq = state.IsHidden ? conversation.LastSeq : null,
                IsSilenced = state.IsSilenced,
                JoinedAt = joinedAt,
                CreatedAt = joinedAt,
                IsDeleted = deletedAt is not null,
                DeletedAt = deletedAt,
                ConcurrencyStamp = Stamp(),
            };
        }

        /// <summary>
        /// 系统提示的文案（成员变动用登录名，与服务一致）
        /// </summary>
        /// <param name="entry">系统提示</param>
        /// <returns>简体中文的提示</returns>
        private string SystemText(DemoChatEntry entry)
        {
            var key = entry.SystemKey!;
            var names = entry.SystemNames;
            // 邀请与移出要操作人和一串名字，转让要前后两位群主，其余只有一个人
            return key switch
            {
                ChatMessages.SystemMembersInvited or ChatMessages.SystemMembersRemoved => Text(key, ("operator", entry.SystemOperator), ("names", NamesOf(names))),
                ChatMessages.SystemOwnerTransferred => Text(key, ("from", entry.SystemOperator), ("to", names[0])),
                _ => Text(key, ("name", names[0])),
            };
        }

        /// <summary>
        /// 系统提示里的一串名字
        /// </summary>
        /// <remarks>
        /// 超过上限只列前几个，后面写总人数
        /// </remarks>
        /// <param name="names">登录名</param>
        /// <returns>拼好的名字</returns>
        private string NamesOf(List<string> names)
        {
            var separator = Text(ChatMessages.SystemNamesSeparator);
            return names.Count <= ChatRules.MaxNamesInSystemMessage
                ? string.Join(separator, names)
                : Text(ChatMessages.SystemNamesMore, ("names", string.Join(separator, names.Take(ChatRules.MaxNamesInSystemMessage))), ("count", names.Count));
        }

        /// <summary>
        /// 合并转发的正文，附件取里面每一条的
        /// </summary>
        /// <param name="entry">合并转发的这条消息</param>
        /// <param name="files">附件清单，里面每一条的附件补进来</param>
        /// <returns>聊天记录的 JSON</returns>
        private string RecordOf(DemoChatEntry entry, List<ChatMessageAttachment> files)
        {
            var source = entry.RecordSource!;
            // 每一条照原样抄下发送人、时间、正文与附件
            List<ChatRecordItem> items = [.. entry.RecordItems.Select(i => new ChatRecordItem(users[i.Sender!].Id, i.Sender, i.Time, i.Type, i.Content, [.. i.Assets.Select(asset => attachments[asset])]))];
            // 来源是单聊就记两个人，按在转发内容里出现的先后；是群就只记群名
            IReadOnlyList<string> participants = source.Type == ChatConversationType.Single
                ? [.. source.Members.Keys.OrderBy(name => entry.RecordItems.FindIndex(i => i.Sender == name) is var index and >= 0 ? index : int.MaxValue)]
                : [];
            var grouped = source.Type is ChatConversationType.Group or ChatConversationType.Department;
            files.AddRange(items.SelectMany(static i => i.Attachments).DistinctBy(static a => a.FileId));
            return JsonSerializer.Serialize(new ChatRecord(source.Type, grouped ? source.Name : null, participants, items), _recordJson.ChatRecord);
        }

        /// <summary>
        /// 会话列表上的最后一条预览
        /// </summary>
        /// <param name="entry">剧本里的消息</param>
        /// <param name="message">消息行</param>
        /// <returns>预览文字</returns>
        private string PreviewOf(DemoChatEntry entry, SysChatMessage message)
            => message.IsRecalled ? Text(ChatMessages.PreviewRecalled)
                : entry.IsAnnouncement ? Text(ChatMessages.SystemAnnouncement, ("text", ChatRules.Truncate(entry.Content!, 60)))
                : BodyOf(entry, message);

        /// <summary>
        /// 一条消息的文字摘要（与服务的预览同法）
        /// </summary>
        /// <param name="entry">剧本里的消息</param>
        /// <param name="message">消息行</param>
        /// <returns>摘要，超长截断</returns>
        private string BodyOf(DemoChatEntry entry, SysChatMessage message)
        {
            var files = ChatAttachmentsJson.Deserialize(message.Attachments);
            // 图片、语音、文件、通话与聊天记录用固定说法，文本取正文
            var body = entry.Type switch
            {
                ChatMessageType.Image => files.Count > 1 ? Text(ChatMessages.PreviewImages, ("count", files.Count)) : Text(ChatMessages.PreviewImage),
                ChatMessageType.Voice => Text(ChatMessages.PreviewVoice, ("seconds", files.Count > 0 ? files[0].DurationSeconds ?? 0 : 0)),
                ChatMessageType.File => files.Count > 1 ? Text(ChatMessages.PreviewFiles, ("count", files.Count)) : Text(ChatMessages.PreviewFile, ("name", files.Count > 0 ? files[0].FileName : string.Empty)),
                ChatMessageType.Call => Text(entry.Call!.Media switch
                {
                    ChatCallMedia.Video => ChatMessages.PreviewVideoCall,
                    ChatCallMedia.Screen => ChatMessages.PreviewScreenShare,
                    _ => ChatMessages.PreviewVoiceCall,
                }),
                ChatMessageType.Record => Text(ChatMessages.PreviewRecord),
                _ => message.Content ?? string.Empty,
            };
            return ChatRules.Truncate(body.Trim(), ChatRules.MaxPreviewLength);
        }

        /// <summary>
        /// 取一句简体中文的文案
        /// </summary>
        /// <remarks>
        /// 缺了这句即抛出：用到的文案键都在聊天的消息目录里，缺失是缺陷
        /// </remarks>
        /// <param name="key">文案键</param>
        /// <param name="arguments">代入的参数</param>
        /// <returns>文案</returns>
        private string Text(string key, params (string Name, object? Value)[] arguments)
        {
            var values = arguments.ToDictionary(static a => a.Name, static a => a.Value, StringComparer.Ordinal);
            return localizer.Resolve(key, Locale, values).TryGetValue(out var text)
                ? text.Text
                : throw new InvalidOperationException($"Chat text '{key}' is missing for locale '{Locale}'.");
        }
    }
}
