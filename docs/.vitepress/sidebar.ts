import type { DefaultTheme } from "vitepress";

// 全站文章的唯一清单：侧栏、首页的文档地图、顶部导航与机读资产的栏目名都从这里取

/** 一篇文章：显示名、地址，以及跟在标题后面的特色短语（只给有特色的能力写） */
export interface Article {
  text: string;
  link: string;
  /** 一眼看出这项能力特别在哪，不超过 8 个字 */
  tag?: string;
}

/** 阶段里的一组文章；阶段内容少时只有一组，不写组名 */
export interface ArticleGroup {
  text?: string;
  items: Article[];
}

/** 学习阶段：按顺序读即从零到能独立负责整个项目 */
export interface Stage {
  /** 目录名，也是地址的第一段 */
  dir: string;
  text: string;
  /** 跟在阶段名后面的说明 */
  hint: string;
  groups: ArticleGroup[];
}

export const stages: Stage[] = [
  {
    dir: "start",
    text: "开始",
    hint: "认识它，跑起来",
    groups: [
      {
        items: [
          { text: "简介", link: "/start/introduction" },
          { text: "特色与功能", link: "/start/features", tag: "看亮点" },
          { text: "快速上手", link: "/start/quick-start" },
          { text: "核心概念", link: "/start/concepts" },
          { text: "目录结构", link: "/start/structure" },
          { text: "为什么是曦寒", link: "/start/why" },
        ],
      },
    ],
  },
  {
    dir: "tutorial",
    text: "入门",
    hint: "做出第一个功能",
    groups: [
      {
        items: [
          { text: "创建你的项目", link: "/tutorial/your-project" },
          { text: "给现有功能加一个字段", link: "/tutorial/add-field" },
          { text: "第一个功能：后端", link: "/tutorial/backend" },
          { text: "第一个功能：前端", link: "/tutorial/frontend" },
          { text: "代码生成", link: "/tutorial/code-generation", tag: "从表到整页" },
        ],
      },
    ],
  },
  {
    dir: "basics",
    text: "基础",
    hint: "每天都会用到",
    groups: [
      {
        text: "后端",
        items: [
          { text: "能力包", link: "/basics/package" },
          { text: "操作", link: "/basics/operation", tag: "一份契约三协议" },
          { text: "实体", link: "/basics/entity" },
          { text: "仓储与查询", link: "/basics/query" },
          { text: "事务与并发", link: "/basics/transaction" },
          { text: "错误处理", link: "/basics/error" },
          { text: "种子数据", link: "/basics/seed" },
          { text: "配置", link: "/basics/configuration" },
        ],
      },
      {
        text: "前后端共用",
        items: [
          { text: "权限码", link: "/basics/permission" },
          { text: "页面、菜单与路由", link: "/basics/page" },
          { text: "契约与请求", link: "/basics/contract", tag: "前端代码自动生成" },
          { text: "多语言与时区", link: "/basics/i18n", tag: "10 种语言" },
          { text: "调试", link: "/basics/debugging" },
        ],
      },
      {
        text: "前端",
        items: [
          { text: "列表页", link: "/basics/list-page", tag: "一份定义出整页" },
          { text: "编辑表单", link: "/basics/form" },
          { text: "自定义页面", link: "/basics/custom-page" },
          { text: "页面状态", link: "/basics/page-state" },
          { text: "常用组件与图标", link: "/basics/components" },
          { text: "布局、主题与样式", link: "/basics/theme", tag: "整站换肤" },
        ],
      },
    ],
  },
  {
    dir: "advanced",
    text: "进阶",
    hint: "用好平台能力",
    groups: [
      {
        text: "身份与权限",
        items: [
          { text: "登录与会话", link: "/advanced/authentication", tag: "通行密钥" },
          { text: "账号安全", link: "/advanced/account-security", tag: "双因素" },
          { text: "角色与授权", link: "/advanced/authorization", tag: "多层收窄" },
          { text: "数据权限", link: "/advanced/data-permission", tag: "管到行和列" },
          { text: "访问策略与权限条件", link: "/advanced/access-policy" },
          { text: "组织架构", link: "/advanced/organization" },
          { text: "多租户", link: "/advanced/multi-tenancy", tag: "共库或独立库" },
          { text: "套餐与配额", link: "/advanced/edition" },
        ],
      },
      {
        text: "平台能力",
        items: [
          { text: "参数、字典与编号", link: "/advanced/settings" },
          { text: "缓存", link: "/advanced/caching" },
          { text: "事件与后台任务", link: "/advanced/events" },
          { text: "定时任务", link: "/advanced/scheduling" },
          { text: "文件", link: "/advanced/file", tag: "秒传与断点续传" },
          { text: "导入与导出", link: "/advanced/import-export" },
          { text: "消息通知", link: "/advanced/notification" },
          { text: "机器人", link: "/advanced/bot", tag: "群内可互动" },
          { text: "实时推送", link: "/advanced/realtime" },
          { text: "审计日志", link: "/advanced/auditing", tag: "全链路追踪" },
          { text: "开放平台", link: "/advanced/open-platform", tag: "签名与 OIDC" },
          { text: "Webhook", link: "/advanced/webhook" },
          { text: "调用外部接口", link: "/advanced/http-client" },
        ],
      },
    ],
  },
  {
    dir: "mastery",
    text: "精通",
    hint: "特色功能与扩展",
    groups: [
      {
        text: "特色功能",
        items: [
          { text: "灵动岛", link: "/mastery/dynamic-island" },
          { text: "欢迎页与页面引导", link: "/mastery/onboarding" },
          { text: "工作台", link: "/mastery/workbench" },
          { text: "工作流", link: "/mastery/workflow", tag: "拖拽设计" },
          { text: "单据接入审批", link: "/mastery/approval" },
          { text: "表单与发起中心", link: "/mastery/forms", tag: "零代码" },
          { text: "报表与数据大屏", link: "/mastery/reporting", tag: "拖拽设计" },
          { text: "打印模板", link: "/mastery/printing", tag: "拖拽设计" },
          { text: "聊天与音视频通话", link: "/mastery/chat" },
          { text: "AI 助手与知识库", link: "/mastery/ai" },
          { text: "插件", link: "/mastery/plugins", tag: "进程外隔离" },
          { text: "编写插件", link: "/mastery/plugin-development" },
        ],
      },
      {
        text: "原理与扩展",
        items: [
          { text: "操作管道", link: "/mastery/pipeline" },
          { text: "数据库", link: "/mastery/database", tag: "三种正式库" },
          { text: "设计器接入", link: "/mastery/designers" },
        ],
      },
    ],
  },
  {
    dir: "engineering",
    text: "工程",
    hint: "协作、上线与运维",
    groups: [
      {
        text: "协作",
        items: [
          { text: "开发流程", link: "/engineering/process" },
          { text: "测试", link: "/engineering/testing" },
          { text: "联调框架与组件库", link: "/engineering/source-debugging" },
          { text: "用 AI 辅助开发", link: "/engineering/ai", tag: "MCP 与技能" },
        ],
      },
      {
        text: "部署",
        items: [
          { text: "部署总览", link: "/engineering/deploy" },
          { text: "Docker Compose", link: "/engineering/docker" },
          { text: "Linux", link: "/engineering/linux" },
          { text: "Windows", link: "/engineering/windows" },
          { text: "Nginx 与 HTTPS", link: "/engineering/nginx" },
          { text: "多实例集群", link: "/engineering/cluster" },
          { text: "配置中心 Nacos", link: "/engineering/nacos" },
          { text: "通话中继 TURN", link: "/engineering/turn" },
          { text: "公开演示站点", link: "/engineering/demo-site" },
        ],
      },
      {
        text: "运维",
        items: [
          { text: "表结构升级", link: "/engineering/schema", tag: "启动时自动" },
          { text: "版本升级", link: "/engineering/upgrade" },
          { text: "备份与恢复", link: "/engineering/backup" },
          { text: "监控与日志", link: "/engineering/monitoring" },
          { text: "安全加固", link: "/engineering/security" },
        ],
      },
    ],
  },
  {
    dir: "reference",
    text: "参考",
    hint: "随用随查",
    groups: [
      {
        items: [
          { text: "接口约定", link: "/reference/api" },
          { text: "配置项", link: "/reference/configuration" },
          { text: "命令行", link: "/reference/cli" },
          { text: "数据表", link: "/reference/data-model" },
          { text: "概念速览", link: "/reference/glossary" },
          { text: "常见问题与排查", link: "/reference/troubleshooting" },
          { text: "更新日志", link: "/changelog" },
        ],
      },
    ],
  },
];

/** 条目的侧栏写法：标题后面跟特色短语；翻页处只用标题 */
function toItem({ text, link, tag }: Article): DefaultTheme.SidebarItem {
  return {
    text: tag ? `${text}<span class="doc-tag">${tag}</span>` : text,
    link,
    docFooterText: text,
  };
}

/** 全站共用的侧栏：阶段为一级、组为二级，缺省全部展开 */
export const sidebar: DefaultTheme.SidebarItem[] = stages.map((stage) => ({
  text: `${stage.text}<span class="doc-hint">${stage.hint}</span>`,
  collapsed: false,
  items: stage.groups.flatMap((group) =>
    group.text
      ? [{ text: group.text, collapsed: false, items: group.items.map(toItem) }]
      : group.items.map(toItem),
  ),
}));
