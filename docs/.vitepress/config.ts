import { createRequire } from "node:module";
import type { DefaultTheme } from "vitepress";
import { defineXiHanConfig } from "@xihanfun/vitepress-theme/config";
const require = createRequire(import.meta.url);

// 导航末项显示的版本号取自前端的 package.json（与后端 Directory.Build.props 同号），发版时只改那一处
const { version } = require("../../frontend/package.json");

// 站点地址，与 package.json 的 homepage 一致；sitemap.xml 与 llms.txt 里的链接都以它开头
const site: string = "https://basicapp.docs.xihanfun.com";
const title: string = "曦寒基础应用文档";
const description: string = "基于 .NET + Vue 的超高颜值通用中后台开发框架，开箱即用";
const keywords: string =
  "曦寒,曦寒懿,基础应用,中后台,多租户,权限,能力包,操作契约,官方文档,开源,XiHanFun,XiHan.BasicApp";

// 侧栏条目：[显示名, 链接]；分组与条目的序号由数组顺序自动生成，文本里不手写数字
type Entry = [text: string, link: string];
interface Group {
  text: string;
  items: Entry[];
  collapsed?: boolean;
}

// 分组编为「1.」「2.」，组内条目编为「1.1」「1.2」
function numbered(groups: Group[]): DefaultTheme.SidebarItem[] {
  return groups.map((group, groupIndex) => ({
    text: `${groupIndex + 1}. ${group.text}`,
    collapsed: group.collapsed ?? false,
    items: group.items.map(([text, link], itemIndex) => ({
      text: `${groupIndex + 1}.${itemIndex + 1} ${text}`,
      link,
    })),
  }));
}

const guideSidebar = numbered([
  {
    text: "开始",
    items: [
      ["应用简介", "/introduction"],
      ["为什么是曦寒", "/why-xihan"],
      ["设计取舍", "/why"],
      ["系统概述", "/overview"],
      ["开发环境", "/dev-environment"],
      ["快速开始", "/getting-started"],
      ["目录结构", "/project-structure"],
      ["常见问题", "/faq"],
    ],
  },
  {
    text: "学习路线",
    items: [
      ["新手路线", "/guide/beginner"],
      ["动手加一个业务功能", "/guide/first-feature"],
      ["大型项目路线", "/guide/large-project"],
      ["二次开发路线", "/guide/customization"],
    ],
  },
  {
    text: "AI 辅助开发",
    items: [
      ["For Agents", "/ai/agents"],
      ["MCP Server", "/ai/mcp"],
      ["LLMs.txt", "/ai/llms"],
    ],
  },
  {
    text: "参考",
    items: [
      ["接口对接指南", "/api-guide"],
      ["配置参考", "/configuration"],
      ["功能清单", "/features"],
      ["功能预览", "/preview"],
      ["更新日志", "/changelog"],
    ],
  },
]);

const conceptsSidebar = numbered([
  {
    text: "概念总览",
    items: [["本站概念地图", "/concepts/"]],
  },
  {
    text: "应用形态",
    items: [
      ["前后端分离开发", "/concepts/frontend-backend-separation"],
      ["中后台应用", "/concepts/admin-console"],
      ["多租户 SaaS", "/concepts/multi-tenancy"],
    ],
  },
  {
    text: "身份与访问控制",
    items: [
      ["RBAC、ABAC 与数据权限", "/concepts/access-control"],
      ["JWT、OAuth 2.0 与 OIDC", "/concepts/authentication"],
    ],
  },
  {
    text: "实时通信",
    items: [["WebSocket 与 SignalR", "/concepts/realtime"]],
  },
  {
    text: "部署运维",
    items: [
      ["反向代理与负载均衡", "/concepts/reverse-proxy"],
      ["HTTPS 与证书", "/concepts/https"],
      ["容器与编排", "/concepts/containers"],
      ["集群与水平扩展", "/concepts/cluster"],
      ["配置中心与服务发现", "/concepts/config-center"],
    ],
  },
]);

const deploymentSidebar = numbered([
  {
    text: "部署",
    items: [
      ["部署总览", "/deployment"],
      ["部署前准备", "/deployment/prerequisites"],
    ],
  },
  {
    text: "单台服务器",
    items: [
      ["Docker Compose 一体部署", "/deployment/docker-compose"],
      ["Linux 原生部署", "/deployment/linux"],
      ["Windows 部署", "/deployment/windows"],
      ["反向代理与 HTTPS", "/deployment/nginx"],
      ["首次初始化与表结构升级", "/deployment/initialization"],
      ["公开演示站点", "/deployment/demo-site"],
    ],
  },
  {
    text: "集群与扩展",
    items: [
      ["多实例集群", "/deployment/cluster"],
      ["配置中心 Nacos", "/deployment/nacos"],
      ["语音视频通话中继", "/deployment/turn"],
    ],
  },
  {
    text: "运维",
    items: [
      ["健康检查与监控", "/deployment/monitoring"],
      ["日志", "/deployment/logging"],
      ["备份与恢复", "/deployment/backup"],
      ["版本升级", "/deployment/upgrade"],
      ["安全加固", "/deployment/security"],
      ["故障排查", "/deployment/troubleshooting"],
    ],
  },
]);

const backendSidebar = numbered([
  {
    text: "架构与开发",
    items: [
      ["架构总览", "/backend/introduction"],
      ["请求生命周期", "/backend/request-lifecycle"],
      ["开发流程", "/backend/development"],
      ["新增能力包", "/backend/package"],
      ["实体基类", "/backend/entity"],
      ["数据库配置", "/backend/database"],
      ["数据模型", "/backend/data-model"],
    ],
  },
  {
    text: "身份、权限与租户",
    items: [
      ["统一认证", "/backend/authentication"],
      ["权限管理", "/backend/permission"],
      ["数据权限与字段安全", "/backend/data-permission"],
      ["访问策略与权限条件", "/backend/access-policy"],
      ["组织架构", "/backend/organization"],
      ["多租户 SaaS", "/backend/multi-tenancy"],
    ],
  },
  {
    text: "平台能力",
    items: [
      ["缓存与异步", "/backend/caching"],
      ["定时任务", "/backend/scheduling"],
      ["消息通知", "/backend/messaging"],
      ["实时推送", "/backend/realtime"],
      ["文件与存储", "/backend/file"],
      ["日志审计", "/backend/logging"],
      ["健康与可观测性", "/backend/health-observability"],
      ["系统设置", "/backend/settings"],
      ["开放平台", "/backend/open-api"],
    ],
  },
  {
    text: "可选模块",
    items: [
      ["工作台", "/backend/workbench"],
      ["工作流", "/backend/workflow"],
      ["表单与发起中心", "/backend/forms"],
      ["约束规则与审批", "/backend/approval"],
      ["在线聊天", "/backend/chat"],
      ["打印模板", "/backend/printing"],
      ["报表与数据大屏", "/backend/reporting"],
      ["AI 能力", "/backend/ai"],
      ["插件", "/backend/plugins"],
    ],
  },
  {
    text: "工具",
    items: [
      ["命令行", "/backend/cli"],
      ["表结构升级", "/backend/upgrade"],
      ["代码生成", "/backend/code-generation"],
      ["契约导出与生成", "/backend/contracts"],
    ],
  },
]);

const frontendSidebar = numbered([
  {
    text: "基础",
    items: [
      ["框架简介", "/frontend/introduction"],
      ["开发流程", "/frontend/development"],
      ["菜单与路由", "/frontend/routing"],
      ["契约与请求", "/frontend/request"],
      ["Schema 驱动页面", "/frontend/schema-page"],
      ["权限与脱敏", "/frontend/permission"],
    ],
  },
  {
    text: "界面与体验",
    items: [
      ["布局与主题", "/frontend/theme"],
      ["国际化与时区", "/frontend/i18n"],
      ["字体图标", "/frontend/icon"],
      ["常用组件", "/frontend/components"],
      ["灵动岛", "/frontend/dynamic-island"],
      ["新版欢迎页", "/frontend/welcome"],
      ["页面引导", "/frontend/guide"],
    ],
  },
  {
    text: "集成",
    items: [
      ["实时通信", "/frontend/realtime"],
      ["设计器接入", "/frontend/designers"],
    ],
  },
]);

// 每个顶部导航板块各自一份侧栏，由路径前缀决定用哪一份；层级相同的前缀按登记顺序匹配，
// 所以 /deployment 要排在 / 之前。首页是 layout: home，不落任何一份
const sidebar: DefaultTheme.Sidebar = {
  "/backend/": backendSidebar,
  "/frontend/": frontendSidebar,
  "/concepts/": conceptsSidebar,
  "/guide/": guideSidebar,
  "/ai/": guideSidebar,
  "/deployment": deploymentSidebar,
  "/": guideSidebar,
};

const nav: DefaultTheme.NavItem[] = [
  {
    text: "指南",
    activeMatch:
      "^/(introduction|why-xihan|why|overview|dev-environment|getting-started|project-structure|faq|api-guide|configuration|features|preview|changelog|guide/.*|ai/.*)$",
    items: [
      {
        text: "快速开始",
        items: [
          { text: "介绍", link: "/introduction" },
          { text: "快速上手", link: "/getting-started" },
          { text: "常见问题", link: "/faq" },
        ],
      },
      {
        text: "学习路线",
        items: [
          { text: "新手路线", link: "/guide/beginner" },
          { text: "动手加一个业务功能", link: "/guide/first-feature" },
          { text: "大型项目路线", link: "/guide/large-project" },
          { text: "二次开发路线", link: "/guide/customization" },
        ],
      },
      {
        text: "AI 辅助开发",
        items: [
          { text: "For Agents", link: "/ai/agents" },
          { text: "MCP Server", link: "/ai/mcp" },
        ],
      },
    ],
  },
  { text: "概念", link: "/concepts/", activeMatch: "/concepts/" },
  { text: "后端", link: "/backend/introduction", activeMatch: "/backend/" },
  { text: "前端", link: "/frontend/introduction", activeMatch: "/frontend/" },
  { text: "部署", link: "/deployment", activeMatch: "^/deployment" },
  {
    text: "生态",
    items: [
      {
        text: "官方生态",
        items: [
          { text: "社区官网", link: "https://www.xihanfun.com" },
          { text: "开发框架", link: "https://framework.docs.xihanfun.com" },
          { text: "视图组件", link: "https://ui.docs.xihanfun.com" },
          { text: "基础应用", link: "/" },
        ],
      },
      {
        text: "设计器",
        items: [
          { text: "打印设计器", link: "https://print.docs.xihanfun.com" },
          { text: "流程设计器", link: "https://flow.docs.xihanfun.com" },
          { text: "表单设计器", link: "https://form.docs.xihanfun.com" },
          { text: "报表设计器", link: "https://report.docs.xihanfun.com" },
        ],
      },
    ],
  },
  {
    text: "支持",
    items: [
      { text: "公约", link: "https://docs.xihanfun.com/cosmos/code-of-conduct" },
      { text: "参与", link: "https://docs.xihanfun.com/cosmos/contributing" },
      { text: "赞助", link: "https://docs.xihanfun.com/cosmos/sponsor" },
    ],
  },
  {
    text: `v${version}`,
    items: [
      { text: "更新日志", link: "/changelog" },
      { text: "旧版文档", link: "https://github.com/XiHanFun/XiHan.BasicApp/tree/release/v5/docs" },
    ],
  },
];

export default defineXiHanConfig({
  title,
  description,
  keywords,
  repo: "XiHan.BasicApp",
  // 构建时产出 sitemap.xml 供搜索引擎发现全部页面；public/robots.txt 指向它
  sitemap: { hostname: site },
  llms: {
    title: "曦寒基础应用",
    summary:
      "后端基于 .NET 10 与 XiHan.Framework 的能力包与操作契约（一份契约同时服务 HTTP / gRPC / MCP），前端基于 Vue 与 XiHan.UI，契约层由后端 openapi.json 生成；内置多租户、RBAC + Deny + 继承委托 + 数据范围 + 字段安全 + ABAC 的权限体系。",
    site,
    sections: [
      { dir: ".", label: "开始" },
      { dir: "guide", label: "学习路线" },
      { dir: "concepts", label: "概念" },
      { dir: "ai", label: "AI 辅助开发" },
      { dir: "backend", label: "后端手册" },
      { dir: "frontend", label: "前端手册" },
      { dir: "deployment", label: "部署" },
    ],
    bundles: [
      { name: "backend", label: "后端手册", dirs: ["backend"] },
      { name: "frontend", label: "前端手册", dirs: ["frontend"] },
      { name: "deployment", label: "部署", dirs: ["deployment"] },
    ],
  },
  themeConfig: {
    // 左上角显示的项目名；浏览器标签与搜索结果用上面的 title
    siteTitle: "XiHan.BasicApp",
    nav,
    sidebar,
  },
});
