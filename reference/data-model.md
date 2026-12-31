来源：https://basicapp.docs.xihanfun.com/reference/data-model

# 数据表

按能力包列出全部数据表，用来查某份数据存在哪张表。字段不在这里列：`sys_` 开头的表和它们的每一列都带中文说明，用数据库工具打开就能看到。

实体类在 `backend/src/XiHan.BasicApp.<包>/Domain/Entities/`，`sys_user` 对应 `SysUser`。

只知道页面、不知道是哪张表时，按 F12 看它请求的地址。比如用户列表请求的是 `/api/users`，到对应包的 `Operations/Users/` 里打开那个操作，用的哪个实体就是哪张表。

::: warning 能查，不要直接改
权限、参数、字典这些数据都有缓存，直接改库页面不会变，也不会留下日志。要改就走页面或接口。
:::

「在哪」一列有三种：

| 写法 | 意思 |
| --- | --- |
| 平台 | 在平台库，全系统一份 |
| 分侧 | 在平台库，平台和每个租户各有自己的行，用 `owner_tenant_id` 区分，平台一侧是 `platform` |
| 租户 | 跟着租户走：共库时在平台库，用 `tenant_id` 区分；独立库时在租户自己的库 |

没有装配的可选模块不会建表。表之间不建外键，只存对方的 ID，核心几张表的关系是这样：

<ArchDataModelDiagram />

多数表都有这几列，下面不再重复：主键 `id`、并发戳 `concurrency_stamp`、创建与修改的时间和人、软删除标记 `is_deleted`。直接查库时，记得排除 `is_deleted` 为真的行。

## 账号 Identity

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `sys_user` | 账号，平台和租户的都在这里 | 平台 |
| `sys_user_security` | 密码散列、失败次数、锁定、双因素 | 平台 |
| `sys_user_session` | 登录会话 | 平台 |
| `sys_user_device` | 账号登录过的设备 | 平台 |
| `sys_user_passkey` | 通行密钥 | 平台 |
| `sys_user_external_login` | 绑定的第三方账号 | 平台 |
| `sys_user_api_credential` | 调开放接口用的凭证 | 平台 |
| `sys_password_history` | 用过的密码散列，防止改回去 | 平台 |
| `sys_user_setting` | 个人偏好、收藏、页面设置 | 平台 |
| `sys_user_notification_preference` | 个人的通知偏好 | 平台 |
| `sys_external_party` | 客户、供应商等外部组织，账号可以挂在它下面 | 分侧 |

## 租户 Tenancy

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `sys_tenant` | 租户 | 平台 |
| `sys_tenant_member` | 从别处加入这个租户的成员 | 平台 |
| `sys_tenant_expiry_reminder` | 发过的到期提醒 | 平台 |
| `sys_edition` | 套餐 | 平台 |
| `sys_edition_grant` | 套餐包含哪些权限码 | 平台 |

## 组织 Organization

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `sys_department` | 部门 | 租户 |
| `sys_department_hierarchy` | 每个部门的全部上级，查下级不用递归 | 租户 |
| `sys_position` | 岗位 | 租户 |
| `sys_user_department` | 谁在哪个部门、什么岗位 | 租户 |

## 权限 Access

角色和用户被授予了哪些权限码，在框架的表 `permission_grant_record` 里。

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `sys_role` | 角色 | 分侧 |
| `sys_user_role` | 谁有哪个角色 | 分侧 |
| `sys_role_inheritance` | 角色继承 | 分侧 |
| `sys_session_role` | 会话当前激活的角色 | 分侧 |
| `sys_menu` | 菜单，所有租户共用一棵树 | 平台 |
| `sys_permission_rule` | 授权的有效期、原因，以及明确拒绝 | 分侧 |
| `sys_permission_condition` | 授权附加的条件，如只限某个网段 | 分侧 |
| `sys_permission_delegation` | 限时委托给别人的权限 | 分侧 |
| `sys_permission_request` | 授权申请 | 租户 |
| `sys_role_data_scope` | 角色的数据范围选了哪些部门 | 分侧 |
| `sys_user_data_scope` | 单独给某人设的数据范围 | 分侧 |
| `sys_user_data_scope_department` | 上一项选了哪些部门 | 分侧 |
| `sys_data_scope_dimension_value` | 部门之外的数据范围维度允许哪些值 | 分侧 |
| `sys_field_security_rule` | 字段能不能看、能不能改 | 分侧 |
| `sys_access_policy` | 访问策略：从哪里、什么时间能访问 | 分侧 |
| `sys_access_policy_condition` | 访问策略的条件 | 分侧 |
| `sys_constraint_rule` | 约束规则，如两个角色不能同时给一个人 | 分侧 |
| `sys_constraint_rule_item` | 约束规则的明细 | 分侧 |
| `sys_step_up_rule` | 哪些操作要二次验证 | 平台 |

## 设置 Settings

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `sys_config` | 系统参数 | 分侧 |
| `sys_dict`、`sys_dict_item` | 字典和字典项 | 分侧 |
| `sys_numbering_rule` | 编号规则 | 分侧 |
| `sys_numbering_allocation` | 发出去的每个编号 | 分侧 |

## 消息 Notification

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `sys_notification` | 通知公告 | 租户 |
| `sys_user_notification` | 每个人收件箱里的一条 | 租户 |
| `sys_notification_tenant_delivery` | 平台群发到各租户的进度 | 租户 |
| `sys_message_template` | 消息模板 | 分侧 |
| `sys_email_config`、`sys_email` | 邮件配置，邮件发送记录 | 分侧 |
| `sys_sms_config`、`sys_sms` | 短信配置，短信发送记录 | 分侧 |
| `sys_bot_config`、`sys_bot_message` | 群机器人配置，机器人消息发送记录 | 分侧 |
| `sys_telegram_bot` | Telegram 机器人 | 平台 |
| `sys_telegram_chat` | 每个 Telegram 会话选的语言 | 平台 |
| `sys_telegram_chat_binding` | Telegram 群绑定了谁 | 分侧 |
| `sys_telegram_message` | 发往 Telegram 的记录 | 平台 |
| `sys_telegram_relay_rule` | Telegram 群与群之间的中转规则 | 平台 |
| `sys_telegram_relay_message` | 中转时哪条消息对应哪条，不存内容 | 平台 |

## 文件 Files

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `sys_file` | 文件信息，内容在存储里 | 租户 |
| `sys_file_storage` | 文件存在哪个存储、什么位置 | 租户 |
| `sys_file_upload` | 进行中的分片上传 | 租户 |
| `sys_storage_config` | 存储配置：本地目录或对象存储 | 分侧 |
| `sys_import_task`、`sys_export_task` | 后台导入任务，后台导出任务 | 租户 |
| `sys_import_history` | 在页面上直接导入的结果 | 租户 |

## 日志 Auditing

都按月分表，表名后面带当月第一天，如 `sys_access_log_20261201`。每一侧的日志在自己那一侧，平台的行 `tenant_id` 是 `platform`。操作日志在框架的表 `audit_record` 里。

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `sys_access_log_…` | 每次接口调用，包括被拒的 | 租户 |
| `sys_login_log_…` | 登录、退出、切换租户、模仿登录 | 租户 |
| `sys_diff_log_…` | 数据改动前后的值 | 租户 |
| `sys_exception_log_…` | 没处理的异常 | 租户 |
| `sys_permission_change_log_…` | 权限变更 | 租户 |
| `sys_condition_hit_…` | 访问策略和权限条件的命中 | 租户 |
| `sys_open_api_log_…` | 别人调用本系统的开放接口 | 租户 |
| `sys_outbound_call_log_…` | 本系统调用外部接口 | 租户 |

## 开放平台 OpenPlatform

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `sys_oauth_app` | 用本系统登录的第三方应用 | 平台 |
| `sys_oauth_code`、`sys_oauth_token` | 授权码，访问令牌与刷新令牌 | 平台 |
| `sys_oauth_consent` | 用户同意过哪些应用 | 平台 |
| `sys_oauth_signing_key` | 签发身份令牌的密钥 | 平台 |
| `sys_webhook_subscription` | Webhook 订阅 | 分侧 |
| `sys_webhook_delivery_…` | Webhook 投递记录，按月分表 | 分侧 |
| `sys_inbound_webhook_…` | 收到的第三方回调原文，按月分表 | 平台 |

## 可选模块

| 模块 | 表 | 存什么 | 在哪 |
| --- | --- | --- | --- |
| Workflow | `sys_workflow_task_record` | 审批记录：谁办理、转办、退回了什么 | 租户 |
| | `sys_workflow_delegation` | 审批代理 | 租户 |
| | `sys_workflow_opinion` | 常用意见 | 租户 |
| | `sys_workflow_message_receipt` | 处理过的流程事件，避免重复通知 | 租户 |
| Forms | `sys_form_template` | 表单模板 | 租户 |
| | `sys_form_template_version` | 表单模板发布过的版本 | 租户 |
| | `sys_form_record` | 填好的单据 | 租户 |
| Printing | `sys_print_template` | 打印模板 | 分侧 |
| Reporting | `sys_report`、`sys_report_version` | 报表，发布过的版本 | 分侧 |
| Chat | `sys_chat_conversation` | 会话：单聊、群聊、助手对话 | 租户 |
| | `sys_chat_conversation_member` | 会话成员与已读位置 | 租户 |
| | `sys_chat_message` | 消息 | 租户 |
| | `sys_chat_message_reaction` | 表情回应 | 租户 |
| | `sys_chat_call`、`sys_chat_call_participant` | 通话，参与的人 | 租户 |
| AI | `sys_ai_provider` | 模型提供商 | 平台 |
| | `sys_ai_prompt` | 提示词 | 平台 |
| | `sys_ai_assistant` | 助手 | 平台 |
| | `sys_ai_mcp_server`、`sys_ai_mcp_tool` | 外部 MCP 服务，拉取到的工具与是否放行 | 平台 |
| | `sys_knowledge_document` | 知识库文档，向量在 Qdrant 里 | 租户 |
| CodeGeneration | `sys_code_gen_data_source` | 外部数据源 | 平台 |
| | `sys_code_gen_table`、`sys_code_gen_table_column` | 导入的表，列配置 | 平台 |
| | `sys_code_gen_template` | 生成模板 | 平台 |
| | `sys_code_gen_history` | 生成历史 | 平台 |
| Plugins | `sys_plugin`、`sys_plugin_version` | 装好的插件，上传过的版本 | 平台 |
| | `sys_plugin_grant` | 批准给插件的授予 | 平台 |

工作台没有自己的表，每个人的看板布局在 `sys_user_setting` 里。

## 表结构版本 Runtime

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `sys_version` | 这个库升级到哪个版本 | 每个库一份 |
| `sys_migration_history` | 每一步升级的执行记录 | 每个库一份 |

## 框架的表

由 XiHan.Framework 定义，没有 `sys_` 前缀。可以查，不要直接改。

| 表 | 存什么 | 在哪 |
| --- | --- | --- |
| `tenant_record` | 租户目录，独立库的连接串加密存在这里 | 平台 |
| `permission_grant_record` | 授给角色、用户的权限码 | 平台 |
| `audit_record` | 操作日志 | 平台 |
| `outbox_message` | 等待派发的事件，卡住时先看它 | 每个库一份 |
| `message_translation` | 在线改过的文案 | 平台 |
| `job_entity`、`trigger_entity` | 定时任务，它们的计划 | 平台 |
| `job_run_entity` | 定时任务每次运行的结果 | 平台 |
| `scheduler_node_entity`、`scheduler_lease_entity` | 参与调度的节点，由谁主导 | 平台 |
| `workflow_definition_record` | 流程定义 | 租户 |
| `workflow_instance_record` | 流程实例 | 租户 |
| `workflow_node_instance_record` | 流程走过的节点 | 租户 |
| `workflow_bookmark_record` | 流程停在哪里等待 | 租户 |
| `platform_workflow_…` | 平台自己的流程，也是上面四张 | 平台 |
| `workflow_lock_record` | 防止同一流程被同时推进 | 平台 |

## 相关

- 新建一张表：[实体与建表](/basics/entity)
- 改列名、搬数据：[表结构升级](/engineering/schema)
- 平台库与租户库怎么分：[数据库](/mastery/database)
