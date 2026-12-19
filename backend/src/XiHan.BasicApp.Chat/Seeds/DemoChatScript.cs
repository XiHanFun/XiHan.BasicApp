// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Chat.Domain.Services;

namespace XiHan.BasicApp.Chat.Seeds;

/// <summary>
/// 一侧的演示聊天剧本
/// </summary>
/// <remarks>
/// 时间按北京时间写：<see cref="At"/> 是往前数第几天的几点几分（至少前一天），<see cref="Ago"/> 是今天往前多少分钟
/// </remarks>
/// <param name="now">种子执行时的当前时间</param>
internal sealed class DemoChatPlan(DateTimeOffset now)
{
    private static readonly TimeSpan _beijing = TimeSpan.FromHours(8);

    /// <summary>
    /// 当前时间
    /// </summary>
    public DateTimeOffset Now { get; } = now;

    /// <summary>
    /// 剧本里的会话
    /// </summary>
    public List<DemoChatScript> Conversations { get; } = [];

    /// <summary>
    /// 往前数第几天的北京时间
    /// </summary>
    /// <param name="days">往前数几天，至少 1</param>
    /// <param name="hour">北京时间的小时</param>
    /// <param name="minute">分钟</param>
    /// <returns>UTC 时间</returns>
    public DateTimeOffset At(int days, int hour, int minute)
    {
        var local = Now.ToOffset(_beijing);
        return new DateTimeOffset(local.Year, local.Month, local.Day, hour, minute, 0, _beijing).AddDays(-days).ToUniversalTime();
    }

    /// <summary>
    /// 今天往前多少分钟
    /// </summary>
    /// <param name="minutes">分钟数</param>
    /// <returns>UTC 时间</returns>
    public DateTimeOffset Ago(int minutes) => Now.AddMinutes(-minutes).ToUniversalTime();

    /// <summary>
    /// 两个人的单聊
    /// </summary>
    /// <param name="first">一方的登录名</param>
    /// <param name="second">另一方的登录名</param>
    /// <returns>会话剧本，接着设成员状态与写消息</returns>
    public DemoChatScript Single(string first, string second)
    {
        var script = new DemoChatScript(ChatConversationType.Single, null, null, null, null);
        script.Join(first, ChatMemberRole.Member, null);
        script.Join(second, ChatMemberRole.Member, null);
        Conversations.Add(script);
        return script;
    }

    /// <summary>
    /// 群聊：发起人是群主，第一条是建群提示
    /// </summary>
    /// <param name="name">群名</param>
    /// <param name="owner">发起人的登录名</param>
    /// <param name="createdAt">建群时间</param>
    /// <param name="members">发起人之外的成员</param>
    /// <returns>会话剧本，接着设成员状态与写消息</returns>
    public DemoChatScript Group(string name, string owner, DateTimeOffset createdAt, params string[] members)
    {
        // 发起人是群主，其余都是普通成员，管理员另用 Admins 设
        var script = new DemoChatScript(ChatConversationType.Group, name, null, owner, createdAt);
        script.Join(owner, ChatMemberRole.Owner, null);
        foreach (var member in members)
        {
            script.Join(member, ChatMemberRole.Member, null);
        }

        Conversations.Add(script);
        return script;
    }

    /// <summary>
    /// 部门群：成员取部门现有的归属
    /// </summary>
    /// <param name="departmentCode">部门编码</param>
    /// <param name="openedAt">部门群打开的时间</param>
    /// <returns>会话剧本，接着设成员状态与写消息</returns>
    public DemoChatScript Department(string departmentCode, DateTimeOffset openedAt)
    {
        var script = new DemoChatScript(ChatConversationType.Department, null, departmentCode, null, openedAt);
        Conversations.Add(script);
        return script;
    }
}

/// <summary>
/// 一个演示会话的剧本
/// </summary>
/// <remarks>
/// 条目按书写顺序成为消息序号；时间不晚于上一条的顺延几十秒，保证时间线递增
/// </remarks>
internal sealed class DemoChatScript
{
    private readonly DateTimeOffset? _createdAt;

    /// <summary>
    /// 开一个会话的剧本
    /// </summary>
    /// <param name="type">会话类型</param>
    /// <param name="name">群名，单聊与部门群为空</param>
    /// <param name="departmentCode">部门群的部门编码，其余为空</param>
    /// <param name="owner">群主的登录名，单聊与部门群为空</param>
    /// <param name="createdAt">创建时间，为空时由第一条消息往前推</param>
    internal DemoChatScript(ChatConversationType type, string? name, string? departmentCode, string? owner, DateTimeOffset? createdAt)
    {
        Type = type;
        Name = name;
        DepartmentCode = departmentCode;
        Owner = owner;
        _createdAt = createdAt;
        // 群聊的第一条是系统写的建群提示
        if (type == ChatConversationType.Group && owner is not null && createdAt is { } at)
        {
            Entries.Add(new DemoChatEntry(ChatMessageType.System, null, null, at) { SystemKey = ChatMessages.SystemGroupCreated, SystemNames = [owner] });
        }
    }

    /// <summary>
    /// 会话类型
    /// </summary>
    public ChatConversationType Type { get; }

    /// <summary>
    /// 群名
    /// </summary>
    public string? Name { get; }

    /// <summary>
    /// 部门群的部门编码
    /// </summary>
    public string? DepartmentCode { get; }

    /// <summary>
    /// 最后的群主
    /// </summary>
    public string? Owner { get; private set; }

    /// <summary>
    /// 群简介
    /// </summary>
    public string? Description { get; private set; }

    /// <summary>
    /// 最后一次发布的群公告
    /// </summary>
    public string? Announcement { get; private set; }

    /// <summary>
    /// 解散提示（解散了的群才有）
    /// </summary>
    public DemoChatEntry? Dissolved { get; private set; }

    /// <summary>
    /// 成员（部门群是对成员状态的设定）
    /// </summary>
    public Dictionary<string, DemoChatMember> Members { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// 消息条目
    /// </summary>
    public List<DemoChatEntry> Entries { get; } = [];

    /// <summary>
    /// 会话的创建时间
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// 群简介
    /// </summary>
    /// <param name="description">群简介</param>
    /// <returns>会话剧本自身，可以接着写</returns>
    public DemoChatScript Describe(string description)
    {
        Description = description;
        return this;
    }

    /// <summary>
    /// 设为群管理员
    /// </summary>
    /// <param name="userNames">登录名，须已是成员</param>
    /// <returns>会话剧本自身，可以接着写</returns>
    public DemoChatScript Admins(params string[] userNames)
    {
        foreach (var userName in userNames)
        {
            Members[userName].Role = ChatMemberRole.Admin;
        }

        return this;
    }

    /// <summary>
    /// 这些人把会话置顶
    /// </summary>
    /// <param name="userNames">登录名</param>
    /// <returns>会话剧本自身，可以接着写</returns>
    public DemoChatScript Pinned(params string[] userNames) => Set(userNames, static m => m.IsPinned = true);

    /// <summary>
    /// 这些人开了免打扰
    /// </summary>
    /// <param name="userNames">登录名</param>
    /// <returns>会话剧本自身，可以接着写</returns>
    public DemoChatScript Muted(params string[] userNames) => Set(userNames, static m => m.IsMuted = true);

    /// <summary>
    /// 这些人被禁言
    /// </summary>
    /// <param name="userNames">登录名</param>
    /// <returns>会话剧本自身，可以接着写</returns>
    public DemoChatScript Silenced(params string[] userNames) => Set(userNames, static m => m.IsSilenced = true);

    /// <summary>
    /// 这些人把会话从列表里隐藏
    /// </summary>
    /// <param name="userNames">登录名</param>
    /// <returns>会话剧本自身，可以接着写</returns>
    public DemoChatScript Hidden(params string[] userNames) => Set(userNames, static m => m.IsHidden = true);

    /// <summary>
    /// 这个人还有几条没读
    /// </summary>
    /// <remarks>
    /// 从最后往前数，碰到自己发的就停（发消息即读到那里）
    /// </remarks>
    /// <param name="userName">登录名</param>
    /// <param name="count">没读的条数</param>
    /// <returns>会话剧本自身，可以接着写</returns>
    public DemoChatScript Unread(string userName, int count) => Set([userName], m => m.Unread = count);

    /// <summary>
    /// 这些人从没打开过会话
    /// </summary>
    /// <param name="userNames">登录名</param>
    /// <returns>会话剧本自身，可以接着写</returns>
    public DemoChatScript NeverRead(params string[] userNames) => Set(userNames, static m => m.Unread = int.MaxValue);

    /// <summary>
    /// 文本消息
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="sender">发送人的登录名</param>
    /// <param name="text">正文</param>
    /// <returns>这条消息，可以接着设回复、回应、置顶等</returns>
    public DemoChatEntry Say(DateTimeOffset at, string sender, string text) => Add(new DemoChatEntry(ChatMessageType.Text, sender, text, at));

    /// <summary>
    /// 图片消息
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="sender">发送人的登录名</param>
    /// <param name="images">一张或多张图片</param>
    /// <returns>这条消息，可以接着设回复、回应、置顶等</returns>
    public DemoChatEntry Image(DateTimeOffset at, string sender, params DemoChatAsset[] images) => Add(new DemoChatEntry(ChatMessageType.Image, sender, null, at) { Assets = [.. images] });

    /// <summary>
    /// 文件消息
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="sender">发送人的登录名</param>
    /// <param name="file">文件</param>
    /// <returns>这条消息，可以接着设回复、回应、置顶等</returns>
    public DemoChatEntry File(DateTimeOffset at, string sender, DemoChatAsset file) => Add(new DemoChatEntry(ChatMessageType.File, sender, null, at) { Assets = [file] });

    /// <summary>
    /// 语音消息
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="sender">发送人的登录名</param>
    /// <param name="voice">语音</param>
    /// <returns>这条消息，可以接着设回复、回应、置顶等</returns>
    public DemoChatEntry Voice(DateTimeOffset at, string sender, DemoChatAsset voice) => Add(new DemoChatEntry(ChatMessageType.Voice, sender, null, at) { Assets = [voice] });

    /// <summary>
    /// 合并转发另一个会话里的几条消息
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="sender">转发人的登录名</param>
    /// <param name="source">消息原来所在的会话</param>
    /// <param name="items">转发的消息，按原来的先后</param>
    /// <returns>合并成的这条聊天记录</returns>
    public DemoChatEntry Forward(DateTimeOffset at, string sender, DemoChatScript source, params DemoChatEntry[] items)
        => Add(new DemoChatEntry(ChatMessageType.Record, sender, null, at) { RecordSource = source, RecordItems = [.. items] });

    /// <summary>
    /// 发布群公告
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="operatorName">发布人的登录名</param>
    /// <param name="text">公告内容，同时成为群现在的公告</param>
    /// <returns>公告在时间线上的提示</returns>
    public DemoChatEntry Announce(DateTimeOffset at, string operatorName, string text)
    {
        Announcement = text;
        return Add(new DemoChatEntry(ChatMessageType.System, operatorName, text, at) { IsAnnouncement = true });
    }

    /// <summary>
    /// 邀请成员入群
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="operatorName">邀请人的登录名</param>
    /// <param name="userNames">受邀人的登录名</param>
    /// <returns>入群提示</returns>
    public DemoChatEntry Invite(DateTimeOffset at, string operatorName, params string[] userNames)
    {
        // 先写入群提示，再把人加进来：成员记着这条提示，种子据此算他从哪一条看起
        var entry = Add(new DemoChatEntry(ChatMessageType.System, null, null, at) { SystemKey = ChatMessages.SystemMembersInvited, SystemOperator = operatorName, SystemNames = [.. userNames] });
        foreach (var userName in userNames)
        {
            Join(userName, ChatMemberRole.Member, entry);
        }

        return entry;
    }

    /// <summary>
    /// 成员自己退群
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="userName">退群人的登录名</param>
    /// <returns>退群提示</returns>
    public DemoChatEntry Leave(DateTimeOffset at, string userName)
    {
        var entry = Add(new DemoChatEntry(ChatMessageType.System, null, null, at) { SystemKey = ChatMessages.SystemMemberLeft, SystemNames = [userName] });
        Members[userName].LeftBy = entry;
        return entry;
    }

    /// <summary>
    /// 群主或管理员把成员移出群
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="operatorName">群主或管理员的登录名</param>
    /// <param name="userNames">被移出的人</param>
    /// <returns>移出提示</returns>
    public DemoChatEntry Remove(DateTimeOffset at, string operatorName, params string[] userNames)
    {
        // 成员留在剧本里，只记下是哪条提示让他离开的，种子据此把成员行写成已删除
        var entry = Add(new DemoChatEntry(ChatMessageType.System, null, null, at) { SystemKey = ChatMessages.SystemMembersRemoved, SystemOperator = operatorName, SystemNames = [.. userNames] });
        foreach (var userName in userNames)
        {
            Members[userName].LeftBy = entry;
        }

        return entry;
    }

    /// <summary>
    /// 转让群主：原群主成为普通成员
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="from">原群主的登录名</param>
    /// <param name="to">新群主的登录名</param>
    /// <returns>转让提示</returns>
    public DemoChatEntry Transfer(DateTimeOffset at, string from, string to)
    {
        Members[from].Role = ChatMemberRole.Member;
        Members[to].Role = ChatMemberRole.Owner;
        Owner = to;
        return Add(new DemoChatEntry(ChatMessageType.System, null, null, at) { SystemKey = ChatMessages.SystemOwnerTransferred, SystemOperator = from, SystemNames = [to] });
    }

    /// <summary>
    /// 群主解散群
    /// </summary>
    /// <param name="at">书写的时间</param>
    /// <param name="owner">群主的登录名</param>
    /// <returns>解散提示</returns>
    public DemoChatEntry Dissolve(DateTimeOffset at, string owner)
    {
        Dissolved = Add(new DemoChatEntry(ChatMessageType.System, null, null, at) { SystemKey = ChatMessages.SystemGroupDissolved, SystemNames = [owner] });
        return Dissolved;
    }

    /// <summary>
    /// 一通已经结束的通话
    /// </summary>
    /// <remarks>
    /// 单聊的受邀人就是对方；群里只点名的成员受邀。接通的照通话时长离开，<paramref name="seconds"/> 只对接通过的通话有意义
    /// </remarks>
    /// <param name="at">发起的时间</param>
    /// <param name="initiator">发起人的登录名</param>
    /// <param name="media">语音、视频或屏幕共享</param>
    /// <param name="reason">结束原因</param>
    /// <param name="seconds">接通后的时长（秒）</param>
    /// <param name="joined">接通过的受邀人，单聊不用给</param>
    /// <param name="rejected">拒接的受邀人，单聊不用给</param>
    /// <param name="missed">没接到的受邀人，单聊不用给</param>
    /// <returns>通话记录这条消息</returns>
    public DemoChatEntry Call(DateTimeOffset at, string initiator, ChatCallMedia media, ChatCallEndReason reason, int seconds = 0, string[]? joined = null, string[]? rejected = null, string[]? missed = null)
    {
        var call = new DemoChatCall(media, reason, seconds, joined ?? [], rejected ?? [], missed ?? []);
        // 单聊不用点名：对方按结束原因归到接通过、拒接或没接到
        if (Type == ChatConversationType.Single)
        {
            var peer = Members.Keys.Single(name => !string.Equals(name, initiator, StringComparison.Ordinal));
            call = reason switch
            {
                ChatCallEndReason.Completed or ChatCallEndReason.Interrupted => call with { Joined = [peer] },
                ChatCallEndReason.Rejected => call with { Rejected = [peer] },
                _ => call with { Missed = [peer] },
            };
        }

        return Add(new DemoChatEntry(ChatMessageType.Call, initiator, null, at) { Call = call });
    }

    /// <summary>
    /// 剧本里出现的所有人
    /// </summary>
    /// <returns>登录名，可能重复</returns>
    public IEnumerable<string> People()
    {
        // 先是成员，再是每条消息涉及的人，两者可能重复
        foreach (var name in Members.Keys)
        {
            yield return name;
        }

        foreach (var entry in Entries)
        {
            foreach (var name in entry.People())
            {
                yield return name;
            }
        }
    }

    /// <summary>
    /// 排出时间线：序号、消息时间与会话创建时间
    /// </summary>
    public void Schedule()
    {
        // 单聊没写创建时间，取第一条消息之前三分钟
        var previous = _createdAt ?? Entries[0].At.AddMinutes(-3);
        CreatedAt = previous;
        for (var i = 0; i < Entries.Count; i++)
        {
            var entry = Entries[i];
            entry.Seq = i + 1;
            // 第一条可以与创建同时，后面的必须晚于上一条
            var start = i == 0 && entry.At >= previous ? entry.At : Later(entry.At, previous);
            // 通话先排出发起、接通与结束；通话记录在结束时才出现，消息时间取结束时间
            if (entry.Call is { } call)
            {
                call.Schedule(start);
                entry.Time = call.EndedAt;
            }
            else
            {
                entry.Time = start;
            }

            previous = entry.Time;
        }
    }

    /// <summary>
    /// 加一个成员
    /// </summary>
    /// <param name="userName">登录名</param>
    /// <param name="role">群内角色</param>
    /// <param name="invitedBy">入群提示，建群时就在的为空</param>
    internal void Join(string userName, ChatMemberRole role, DemoChatEntry? invitedBy)
        => Members[userName] = new DemoChatMember(userName) { Role = role, InvitedBy = invitedBy };

    /// <summary>
    /// 保证晚于上一条的时间
    /// </summary>
    /// <remarks>
    /// 书写的时间不晚于上一条时，从上一条往后顺延 20 到 80 秒
    /// </remarks>
    /// <param name="at">书写的时间</param>
    /// <param name="previous">上一条的时间</param>
    /// <returns>排好的时间</returns>
    private static DateTimeOffset Later(DateTimeOffset at, DateTimeOffset previous)
        => at > previous ? at : previous.AddSeconds(20 + ((previous.Second % 7) * 10));

    /// <summary>
    /// 往时间线末尾追加一条消息
    /// </summary>
    /// <param name="entry">消息</param>
    /// <returns>传入的这条消息，便于接着设置</returns>
    private DemoChatEntry Add(DemoChatEntry entry)
    {
        Entries.Add(entry);
        return entry;
    }

    /// <summary>
    /// 改这些成员的状态
    /// </summary>
    /// <param name="userNames">登录名</param>
    /// <param name="change">怎么改</param>
    /// <returns>会话剧本自身，可以接着写</returns>
    private DemoChatScript Set(IEnumerable<string> userNames, Action<DemoChatMember> change)
    {
        foreach (var userName in userNames)
        {
            // 部门群的成员由部门归属决定、剧本里没登记，先补一个只装状态的
            if (!Members.TryGetValue(userName, out var member))
            {
                member = new DemoChatMember(userName);
                Members[userName] = member;
            }

            change(member);
        }

        return this;
    }
}

/// <summary>
/// 剧本里的一个成员
/// </summary>
/// <param name="userName">登录名</param>
internal sealed class DemoChatMember(string userName)
{
    /// <summary>
    /// 登录名
    /// </summary>
    public string UserName { get; } = userName;

    /// <summary>
    /// 群内角色
    /// </summary>
    public ChatMemberRole Role { get; set; } = ChatMemberRole.Member;

    /// <summary>
    /// 入群提示（建群时就在的为空）
    /// </summary>
    public DemoChatEntry? InvitedBy { get; set; }

    /// <summary>
    /// 退群或被移出的提示
    /// </summary>
    public DemoChatEntry? LeftBy { get; set; }

    /// <summary>
    /// 免打扰
    /// </summary>
    public bool IsMuted { get; set; }

    /// <summary>
    /// 置顶
    /// </summary>
    public bool IsPinned { get; set; }

    /// <summary>
    /// 被禁言
    /// </summary>
    public bool IsSilenced { get; set; }

    /// <summary>
    /// 从列表里隐藏
    /// </summary>
    public bool IsHidden { get; set; }

    /// <summary>
    /// 还有几条没读（为空即全读了）
    /// </summary>
    public int? Unread { get; set; }
}

/// <summary>
/// 剧本里的一条消息
/// </summary>
/// <param name="type">消息类型</param>
/// <param name="sender">发送人登录名（系统提示为空，群公告是发布人）</param>
/// <param name="content">正文</param>
/// <param name="at">书写的时间</param>
internal sealed class DemoChatEntry(ChatMessageType type, string? sender, string? content, DateTimeOffset at)
{
    /// <summary>
    /// 消息类型
    /// </summary>
    public ChatMessageType Type { get; } = type;

    /// <summary>
    /// 发送人登录名
    /// </summary>
    public string? Sender { get; } = sender;

    /// <summary>
    /// 正文
    /// </summary>
    public string? Content { get; } = content;

    /// <summary>
    /// 书写的时间
    /// </summary>
    public DateTimeOffset At { get; } = at;

    /// <summary>
    /// 附件
    /// </summary>
    public List<DemoChatAsset> Assets { get; init; } = [];

    /// <summary>
    /// 系统提示的文案键
    /// </summary>
    public string? SystemKey { get; init; }

    /// <summary>
    /// 系统提示里的操作人
    /// </summary>
    public string? SystemOperator { get; init; }

    /// <summary>
    /// 系统提示里的成员
    /// </summary>
    public List<string> SystemNames { get; init; } = [];

    /// <summary>
    /// 是不是群公告
    /// </summary>
    public bool IsAnnouncement { get; init; }

    /// <summary>
    /// 通话
    /// </summary>
    public DemoChatCall? Call { get; init; }

    /// <summary>
    /// 合并转发的来源会话
    /// </summary>
    public DemoChatScript? RecordSource { get; init; }

    /// <summary>
    /// 合并转发的消息
    /// </summary>
    public List<DemoChatEntry> RecordItems { get; init; } = [];

    /// <summary>
    /// 回复的消息
    /// </summary>
    public DemoChatEntry? ReplyTo { get; private set; }

    /// <summary>
    /// 提及的人
    /// </summary>
    public List<string> Mentions { get; } = [];

    /// <summary>
    /// 提及所有人
    /// </summary>
    public bool MentionsAll { get; private set; }

    /// <summary>
    /// 发出后几分钟撤回
    /// </summary>
    public int? RecalledAfter { get; private set; }

    /// <summary>
    /// 发出后几分钟编辑过
    /// </summary>
    public int? EditedAfter { get; private set; }

    /// <summary>
    /// 置顶人
    /// </summary>
    public string? PinnedBy { get; private set; }

    /// <summary>
    /// 表情回应
    /// </summary>
    public List<(string UserName, string Emoji)> Reactions { get; } = [];

    /// <summary>
    /// 消息序号（排时间线后才有）
    /// </summary>
    public long Seq { get; set; }

    /// <summary>
    /// 消息时间（排时间线后才有）
    /// </summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>
    /// 算不算未读（用户发的内容与没接到的通话）
    /// </summary>
    /// <param name="userName">看消息的人</param>
    /// <returns>对他算一条未读为真</returns>
    public bool CountsFor(string userName)
        => Type switch
        {
            ChatMessageType.System => false,
            ChatMessageType.Call => Call!.Missed.Contains(userName, StringComparer.Ordinal),
            _ => !string.Equals(Sender, userName, StringComparison.Ordinal),
        };

    /// <summary>
    /// 回复一条消息
    /// </summary>
    /// <param name="original">被回复的消息，须写在这条之前</param>
    /// <returns>消息自身，可以接着设</returns>
    public DemoChatEntry Reply(DemoChatEntry original)
    {
        ReplyTo = original;
        return this;
    }

    /// <summary>
    /// 提及这些人
    /// </summary>
    /// <param name="userNames">登录名</param>
    /// <returns>消息自身，可以接着设</returns>
    public DemoChatEntry Mention(params string[] userNames)
    {
        Mentions.AddRange(userNames);
        return this;
    }

    /// <summary>
    /// 提及所有人
    /// </summary>
    /// <returns>消息自身，可以接着设</returns>
    public DemoChatEntry MentionAll()
    {
        MentionsAll = true;
        return this;
    }

    /// <summary>
    /// 发出后几分钟撤回
    /// </summary>
    /// <param name="minutes">发出后的分钟数</param>
    /// <returns>消息自身，可以接着设</returns>
    public DemoChatEntry Recall(int minutes)
    {
        RecalledAfter = minutes;
        return this;
    }

    /// <summary>
    /// 发出后几分钟编辑过
    /// </summary>
    /// <param name="minutes">发出后的分钟数</param>
    /// <returns>消息自身，可以接着设</returns>
    public DemoChatEntry Edit(int minutes)
    {
        EditedAfter = minutes;
        return this;
    }

    /// <summary>
    /// 被这个人置顶
    /// </summary>
    /// <param name="userName">置顶人的登录名</param>
    /// <returns>消息自身，可以接着设</returns>
    public DemoChatEntry Pin(string userName)
    {
        PinnedBy = userName;
        return this;
    }

    /// <summary>
    /// 这些人回应同一个表情
    /// </summary>
    /// <param name="emoji">表情</param>
    /// <param name="userNames">登录名，按回应的先后</param>
    /// <returns>消息自身，可以接着设</returns>
    public DemoChatEntry React(string emoji, params string[] userNames)
    {
        foreach (var userName in userNames)
        {
            Reactions.Add((userName, emoji));
        }

        return this;
    }

    /// <summary>
    /// 这条消息涉及的人
    /// </summary>
    /// <returns>登录名，可能重复</returns>
    public IEnumerable<string> People()
    {
        // 发送、操作、置顶的人，加上提示、提及与回应里的人，通话再加受邀人；为空的去掉
        List<string?> names = [Sender, SystemOperator, PinnedBy, .. SystemNames, .. Mentions, .. Reactions.Select(static r => r.UserName)];
        if (Call is { } call)
        {
            names.AddRange([.. call.Joined, .. call.Rejected, .. call.Missed]);
        }

        return names.Where(static n => n is not null).Select(static n => n!);
    }
}

/// <summary>
/// 剧本里的一通通话
/// </summary>
/// <param name="Media">媒体</param>
/// <param name="Reason">结束原因</param>
/// <param name="Seconds">接通后的时长</param>
/// <param name="Joined">接通过的受邀人</param>
/// <param name="Rejected">拒接的受邀人</param>
/// <param name="Missed">没接到的受邀人</param>
internal sealed record DemoChatCall(ChatCallMedia Media, ChatCallEndReason Reason, int Seconds, string[] Joined, string[] Rejected, string[] Missed)
{
    /// <summary>
    /// 发起时间
    /// </summary>
    public DateTimeOffset StartedAt { get; private set; }

    /// <summary>
    /// 接通时间（没接通为空）
    /// </summary>
    public DateTimeOffset? AnsweredAt { get; private set; }

    /// <summary>
    /// 结束时间
    /// </summary>
    public DateTimeOffset EndedAt { get; private set; }

    /// <summary>
    /// 通话时长（秒）
    /// </summary>
    public int DurationSeconds => AnsweredAt is { } answered ? Math.Max(0, (int)(EndedAt - answered).TotalSeconds) : 0;

    /// <summary>
    /// 按发起时间排出接通与结束时间
    /// </summary>
    /// <param name="startedAt">发起时间</param>
    public void Schedule(DateTimeOffset startedAt)
    {
        StartedAt = startedAt;
        // 接通过的：响 7 秒接起，再聊满时长；拒接与取消各在响铃途中结束；其余的响到超时没人接
        switch (Reason)
        {
            case ChatCallEndReason.Completed or ChatCallEndReason.Interrupted:
                AnsweredAt = startedAt.AddSeconds(7);
                EndedAt = AnsweredAt.Value.AddSeconds(Seconds);
                break;
            case ChatCallEndReason.Rejected:
                EndedAt = startedAt.AddSeconds(11);
                break;
            case ChatCallEndReason.Cancelled:
                EndedAt = startedAt.AddSeconds(18);
                break;
            default:
                EndedAt = startedAt.AddSeconds(ChatPolicy.DefaultCallRingSeconds);
                break;
        }
    }
}

/// <summary>
/// 演示附件
/// </summary>
/// <param name="FileName">文件名</param>
/// <param name="ContentType">内容类型</param>
/// <param name="Content">文件内容</param>
/// <param name="DurationSeconds">语音时长（秒）</param>
internal sealed record DemoChatAsset(string FileName, string ContentType, byte[] Content, int? DurationSeconds = null);
