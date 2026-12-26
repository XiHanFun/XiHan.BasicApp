import { createRequire } from "node:module";
import type { DefaultTheme } from "vitepress";
import { defineXiHanConfig } from "@xihanfun/vitepress-theme/config";
import { writeRedirects } from "./redirects";
import { sidebar, stages } from "./sidebar";

const require = createRequire(import.meta.url);

// 导航末项显示的版本号取自前端的 package.json（与后端 Directory.Build.props 同号），发版时只改那一处
const { version } = require("../../frontend/package.json");

// 站点地址，与 package.json 的 homepage 一致；sitemap.xml 与 llms.txt 里的链接都以它开头
const site: string = "https://basicapp.docs.xihanfun.com";
const title: string = "曦寒基础应用文档";
const description: string = "基于 .NET + Vue 的超高颜值通用中后台开发框架，开箱即用";
const keywords: string =
  "曦寒,曦寒懿,基础应用,中后台,多租户,权限,能力包,操作契约,官方文档,开源,XiHanFun,XiHan.BasicApp";

const nav: DefaultTheme.NavItem[] = [
  {
    text: "指南",
    activeMatch: "^/(start|tutorial|basics|advanced|mastery|engineering)/",
    // 六个学习阶段，各指向自己的第一篇
    items: stages
      .filter((stage) => stage.dir !== "reference")
      .map((stage) => ({ text: `${stage.text}：${stage.hint}`, link: stage.groups[0].items[0].link })),
  },
  {
    text: "参考",
    activeMatch: "^/(reference/|changelog)",
    items: stages.find((stage) => stage.dir === "reference")!.groups[0].items.map(({ text, link }) => ({ text, link })),
  },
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
  // 正文里的本机地址（如接口文档 localhost:9710/scalar）是给读者点的，不算死链；其余死链照样让构建失败
  ignoreDeadLinks: "localhostLinks",
  // 文章移动过的地址写成跳转页
  buildEnd: ({ outDir }) => writeRedirects(outDir, site),
  llms: {
    title: "曦寒基础应用",
    summary:
      "后端基于 .NET 10 与 XiHan.Framework 的能力包与操作契约（一份契约同时服务 HTTP / gRPC / MCP），前端基于 Vue 与 XiHan.UI，契约层由后端 openapi.json 生成；内置多租户、RBAC + Deny + 继承委托 + 数据范围 + 字段安全 + ABAC 的权限体系。",
    site,
    sections: [{ dir: ".", label: "总览" }, ...stages.map((stage) => ({ dir: stage.dir, label: stage.text }))],
    bundles: stages.map((stage) => ({ name: stage.dir, label: `「${stage.text}」阶段`, dirs: [stage.dir] })),
  },
  themeConfig: {
    // 左上角显示的项目名；浏览器标签与搜索结果用上面的 title
    siteTitle: "XiHan.BasicApp",
    nav,
    sidebar,
  },
});
