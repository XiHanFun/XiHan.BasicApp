// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Chat;

/// <summary>
/// 聊天 Hub 的方法名
/// </summary>
/// <remarks>
/// 服务端推 12 个方法（助手的两个随 N4 发出），客户端可调 4 个；<c>contracts export</c> 一并写进 <c>realtime.json</c>
/// </remarks>
public static class ChatRealtimeMethods
{
    /// <summary>
    /// 收到消息（含自己发的，多端同步）
    /// </summary>
    public const string ReceiveChatMessage = "ReceiveChatMessage";

    /// <summary>
    /// 消息被撤回
    /// </summary>
    public const string ChatMessageRecalled = "ChatMessageRecalled";

    /// <summary>
    /// 会话变更
    /// </summary>
    /// <remarks>
    /// 成员、信息、群主、角色、禁言、置顶消息、个人设置、部门同步与解散，种类见 <see cref="ChangeTypes"/>
    /// </remarks>
    public const string ChatConversationChanged = "ChatConversationChanged";

    /// <summary>
    /// 有人正在输入
    /// </summary>
    public const string ChatTyping = "ChatTyping";

    /// <summary>
    /// 消息被编辑
    /// </summary>
    public const string ChatMessageEdited = "ChatMessageEdited";

    /// <summary>
    /// 表情回应变了
    /// </summary>
    public const string ChatReactionChanged = "ChatReactionChanged";

    /// <summary>
    /// 成员的已读位变了
    /// </summary>
    public const string ChatReadPositionChanged = "ChatReadPositionChanged";

    /// <summary>
    /// 有人上线或离线了
    /// </summary>
    /// <remarks>
    /// 发给他的单聊对端，以及正开着他所在的群或部门群的连接
    /// </remarks>
    public const string ChatPresenceChanged = "ChatPresenceChanged";

    /// <summary>
    /// 助手回复的流式增量（N4）
    /// </summary>
    public const string ChatAssistantDelta = "ChatAssistantDelta";

    /// <summary>
    /// 助手回复结束（N4）
    /// </summary>
    public const string ChatAssistantCompleted = "ChatAssistantCompleted";

    /// <summary>
    /// 通话变了：响铃、接通或结束
    /// </summary>
    /// <remarks>
    /// 载荷是通话此刻的样子，发给参与者的全部连接
    /// </remarks>
    public const string ChatCallChanged = "ChatCallChanged";

    /// <summary>
    /// 对端转来的通话信令（SDP、ICE 候选与静音这类状态）
    /// </summary>
    public const string ChatCallSignal = "ChatCallSignal";

    /// <summary>
    /// 客户端可调：通话信令
    /// </summary>
    /// <remarks>
    /// 核对是这通接通了的电话里的人后转给指定的那个人（没指定即通话里的其他人），不落库
    /// </remarks>
    public const string CallSignal = "CallSignal";

    /// <summary>
    /// 客户端可调：进入会话
    /// </summary>
    /// <remarks>
    /// 核对成员后加入会话组，组里收得到正在输入、成员上下线与多人通话的变化
    /// </remarks>
    public const string JoinConversation = "JoinConversation";

    /// <summary>
    /// 客户端可调：离开会话
    /// </summary>
    public const string LeaveConversation = "LeaveConversation";

    /// <summary>
    /// 客户端可调：正在输入
    /// </summary>
    /// <remarks>
    /// 核对成员后组播给会话里的其他连接，不落库
    /// </remarks>
    public const string Typing = "Typing";

    /// <summary>
    /// 服务端推送的全部方法名（按字母序）
    /// </summary>
    public static IReadOnlyList<string> All { get; } =
    [
        ChatAssistantCompleted, ChatAssistantDelta, ChatCallChanged, ChatCallSignal, ChatConversationChanged, ChatMessageEdited,
        ChatMessageRecalled, ChatPresenceChanged, ChatReactionChanged, ChatReadPositionChanged, ChatTyping, ReceiveChatMessage,
    ];

    /// <summary>
    /// 客户端可调的全部方法名（按字母序）
    /// </summary>
    public static IReadOnlyList<string> Invocations { get; } = [CallSignal, JoinConversation, LeaveConversation, Typing];

    /// <summary>
    /// 会话变更的种类
    /// </summary>
    public static class ChangeTypes
    {
        /// <summary>
        /// 建群
        /// </summary>
        public const string Created = "created";

        /// <summary>
        /// 加了成员
        /// </summary>
        public const string MemberAdded = "member-added";

        /// <summary>
        /// 移出了成员或有人退群
        /// </summary>
        public const string MemberRemoved = "member-removed";

        /// <summary>
        /// 群信息变了
        /// </summary>
        public const string InfoChanged = "info-changed";

        /// <summary>
        /// 转让了群主
        /// </summary>
        public const string OwnerTransferred = "owner-transferred";

        /// <summary>
        /// 禁言或解除
        /// </summary>
        public const string MemberSilenced = "member-silenced";

        /// <summary>
        /// 成员角色变了
        /// </summary>
        public const string MemberRoleChanged = "member-role-changed";

        /// <summary>
        /// 置顶消息变了
        /// </summary>
        public const string PinnedChanged = "pinned-changed";

        /// <summary>
        /// 个人的置顶、免打扰变了（只推本人）
        /// </summary>
        public const string MemberSettingChanged = "member-setting-changed";

        /// <summary>
        /// 随部门归属进了部门群
        /// </summary>
        public const string DepartmentJoined = "department-joined";

        /// <summary>
        /// 随部门归属移出了部门群
        /// </summary>
        public const string DepartmentKicked = "department-kicked";

        /// <summary>
        /// 被移出了会话（只推被移出的人）
        /// </summary>
        /// <remarks>
        /// 群主或管理员移出，或随部门归属移出部门群；他再读这个会话只会被拒绝，端上直接把它拿掉
        /// 留下的成员收到的是 <see cref="MemberRemoved"/> 或 <see cref="DepartmentKicked"/>
        /// </remarks>
        public const string Removed = "removed";

        /// <summary>
        /// 本人退了群（只推本人的连接）
        /// </summary>
        public const string Left = "left";

        /// <summary>
        /// 群被群主解散了
        /// </summary>
        public const string Dissolved = "dissolved";
    }
}
