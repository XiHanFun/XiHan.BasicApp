<div align="center">

<img src="./assets/banner_cn.png" alt="XiHan.BasicApp，基于 .NET + Vue 的超高颜值通用中后台开发框架，开箱即用" />

<h3>超高颜值通用中后台开发框架，开箱即用，AI 时代的不二之选</h3>

<p>
  <a href="https://github.com/XiHanFun/XiHan.BasicApp/actions/workflows/ci.yml"><img alt="CI" src="https://img.shields.io/github/actions/workflow/status/XiHanFun/XiHan.BasicApp/ci.yml?branch=dev&style=flat-square&label=CI" /></a>
  <a href="https://github.com/XiHanFun/XiHan.BasicApp/releases"><img alt="Release" src="https://img.shields.io/github/v/release/XiHanFun/XiHan.BasicApp?style=flat-square&logo=github&label=Release&color=1f6feb" /></a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white" />
  <img alt="Vue" src="https://img.shields.io/badge/Vue-4FC08D?style=flat-square&logo=vuedotjs&logoColor=white" />
  <a href="./LICENSE"><img alt="MIT License" src="https://img.shields.io/github/license/XiHanFun/XiHan.BasicApp?style=flat-square&color=green" /></a>
  <a href="https://github.com/XiHanFun/XiHan.BasicApp/stargazers"><img alt="GitHub Stars" src="https://img.shields.io/github/stars/XiHanFun/XiHan.BasicApp?style=flat-square&logo=github&label=Stars&color=1f6feb" /></a>
  <a href="https://gitee.com/XiHanFun/XiHan.BasicApp"><img alt="Gitee Stars" src="https://gitee.com/XiHanFun/XiHan.BasicApp/badge/star.svg" /></a>
  <a href="https://gitcode.com/XiHanFun/XiHan.BasicApp"><img alt="GitCode Stars" src="https://gitcode.com/XiHanFun/XiHan.BasicApp/star/badge.svg" /></a>
</p>

<p>
  <a href="https://basicapp.docs.xihanfun.com"><b>文档</b></a> ·
  <a href="https://basicapp.xihanfun.com"><b>在线演示</b></a> ·
  <a href="#快速开始"><b>快速开始</b></a> ·
  <a href="https://basicapp.docs.xihanfun.com/start/features"><b>功能清单</b></a> ·
  <a href="https://basicapp.docs.xihanfun.com/changelog"><b>更新日志</b></a>
</p>

<p><a href="./README.md">English</a> | <b>简体中文</b></p>

</div>

XiHan.BasicApp 基于 .NET + Vue，内置多租户（共享库/独立库）、RBAC + ABAC 权限（按钮、数据范围、字段级）、工作流审批、表单/报表/打印设计器、代码生成、聊天与音视频通话、AI 助手、插件、OAuth2/OIDC，支持 PostgreSQL/MySQL/SQL Server，一套接口同时提供 HTTP、gRPC、MCP。属曦寒懿（XiHanFun）开源生态的基础应用。

## 预览

<table>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/theme-light-dark.png"><img src="./assets/preview/theme-light-dark.png" alt="亮 / 暗双主题" /></a><br/><b>亮 / 暗双主题</b></td>
    <td align="center" width="33%"><a href="./assets/preview/theme-colors.png"><img src="./assets/preview/theme-colors.png" alt="动态配色" /></a><br/><b>动态配色</b></td>
    <td align="center" width="33%"><a href="./assets/preview/preference-center.png"><img src="./assets/preview/preference-center.png" alt="偏好中心" /></a><br/><b>偏好中心</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/dashboard.png"><img src="./assets/preview/dashboard.png" alt="工作台" /></a><br/><b>工作台</b></td>
    <td align="center" width="33%"><a href="./assets/preview/schema-list.png"><img src="./assets/preview/schema-list.png" alt="Schema 列表页" /></a><br/><b>Schema 列表页</b></td>
    <td align="center" width="33%"><a href="./assets/preview/command-palette.png"><img src="./assets/preview/command-palette.png" alt="命令面板" /></a><br/><b>命令面板</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/control-center.png"><img src="./assets/preview/control-center.png" alt="多租户控制中心" /></a><br/><b>多租户控制中心</b></td>
    <td align="center" width="33%"><a href="./assets/preview/role-permissions.png"><img src="./assets/preview/role-permissions.png" alt="角色授权" /></a><br/><b>角色授权</b></td>
    <td align="center" width="33%"><a href="./assets/preview/chat.png"><img src="./assets/preview/chat.png" alt="在线聊天" /></a><br/><b>在线聊天</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/workflow-designer.png"><img src="./assets/preview/workflow-designer.png" alt="流程设计器" /></a><br/><b>流程设计器</b></td>
    <td align="center" width="33%"><a href="./assets/preview/form-designer.png"><img src="./assets/preview/form-designer.png" alt="表单设计器" /></a><br/><b>表单设计器</b></td>
    <td align="center" width="33%"><a href="./assets/preview/print-designer.png"><img src="./assets/preview/print-designer.png" alt="打印设计器" /></a><br/><b>打印设计器</b></td>
  </tr>
  <tr>
    <td align="center" width="33%"><a href="./assets/preview/report-designer.png"><img src="./assets/preview/report-designer.png" alt="报表设计器" /></a><br/><b>报表设计器</b></td>
    <td align="center" width="33%"><a href="./assets/preview/data-screen.png"><img src="./assets/preview/data-screen.png" alt="数据大屏" /></a><br/><b>数据大屏</b></td>
    <td align="center" width="33%"><a href="./assets/preview/code-generation.png"><img src="./assets/preview/code-generation.png" alt="代码生成" /></a><br/><b>代码生成</b></td>
  </tr>
</table>

更多截图见[功能预览](https://basicapp.docs.xihanfun.com/start/features)。

## 特性

| 领域 | 能力 |
| --- | --- |
| 交互体验 | 亮暗双主题、Material You 动态配色、偏好云同步、Schema 驱动列表页、命令面板、应用内分屏、小屏适配、10 种语言 |
| 权限与安全 | 服务端权限快照、字段级脱敏、角色继承与职责分离、限时委托、受控模拟登录、OAuth2 / OIDC 服务端 |
| 多租户 | 字段或独立数据库隔离、套餐门控与配额、平台代运维 |
| 审计与运维 | 访问、操作、登录、异常、数据与权限变更日志，TraceId 全链路、字段级变更留痕、发件箱可靠投递、异步导出 |
| 可选模块 | 工作台、工作流与表单、打印与报表设计器、数据大屏、代码生成、在线聊天、AI 知识库、插件，均可整块卸载 |
| 工程底座 | 业务接口即操作，一份契约同时服务 HTTP、gRPC 与 MCP，前端调用由契约生成；菜单、路由与权限码单一真源，结构性测试约束架构 |

完整能力见[功能清单](https://basicapp.docs.xihanfun.com/start/features)。

## 架构

前后端各分应用层、内核层与底座层，横向对齐：应用层放页面与宿主，内核层放平台能力，底座层是自研的 XiHan.UI 与 XiHan.Framework。后端由能力包组成，按 Tier 只能向下依赖；前端的请求、类型与权限码由后端导出的契约生成，菜单与路由由后端登记的页面下发。

<p align="center"><a href="./assets/architecture_cn.png"><img src="./assets/architecture_cn.png" alt="XiHan.BasicApp 架构" /></a></p>

各能力包的职责与依赖规则见[系统概述](https://basicapp.docs.xihanfun.com/start/concepts)。

## 快速开始

```bash
git clone https://github.com/XiHanFun/XiHan.BasicApp.git
cd XiHan.BasicApp
cp .env.example .env
docker compose up -d --build
```

后端镜像从 NuGet 还原 [XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework) 的包；启动时先执行表结构升级与种子，再启动后端。前端位于 `http://localhost:8080`，后端接口位于 `http://localhost:9710`。初始账号为 `superadmin`，密码是 `.env` 里的 `SUPERADMIN_PASSWORD`（缺省 `SuperAdmin@123`），首次登录后立即修改。部署前把 `.env` 里的密码与密钥都换成随机值，其余配置见[部署](https://basicapp.docs.xihanfun.com/engineering/deploy)。

本机开发需 .NET 10 SDK、Node.js 24+、pnpm 11+、PostgreSQL 14+；后端以 NuGet 包引用 XiHan.Framework，克隆下来即可构建，步骤见[快速开始](https://basicapp.docs.xihanfun.com/start/quick-start)与[后端](./backend/README.md)、[前端](./frontend/README.md)工程说明。

## 架构

| 层 | 前端 | 后端 |
| --- | --- | --- |
| 应用层 | 页面与入口 | 启动入口与可选模块 |
| 内核层 | 布局、路由、请求与状态 | 身份、权限、租户、审计与消息 |
| 底座层 | [XiHan.UI](https://github.com/XiHanFun/XiHan.UI) | [XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework) |

## 生态

| 项目 | 说明 |
| --- | --- |
| [XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework) | 基于 .NET 的微内核开发框架 |
| [XiHan.UI](https://github.com/XiHanFun/XiHan.UI) | 框架无关的 Headless UI 组件库 |

## 文档

| 去处 | 内容 |
| --- | --- |
| [文档站](https://basicapp.docs.xihanfun.com) | 指南与专题文档 |
| [在线演示](https://basicapp.xihanfun.com) | 在线体验 |
| [后端工程说明](./backend/README.md) | 能力包分层、工程清单与本地开发 |
| [前端工程说明](./frontend/README.md) | 技术栈、目录结构与本地开发 |
| [更新日志](https://basicapp.docs.xihanfun.com/changelog) | 版本变更与升级须知 |

AI 问答：[Zread](https://zread.ai/XiHanFun/XiHan.BasicApp) · [DeepWiki](https://deepwiki.com/XiHanFun/XiHan.BasicApp)

## 参与

欢迎提交 [Issue](https://github.com/XiHanFun/XiHan.BasicApp/issues) 与 Pull Request，规范见[贡献指南](https://docs.xihanfun.com/cosmos/contributing)。交流：QQ 群 [749791256](https://qm.qq.com/q/VS40ld0zKs)。支持项目：[赞助页](https://docs.xihanfun.com/cosmos/sponsor)。

## 致谢

| 项目 | 借鉴 |
| --- | --- |
| [VbenAdmin](https://github.com/vbenjs/vue-vben-admin) | 部分架构与视觉的灵感来源 |
| [SoybeanAdmin](https://github.com/soybeanjs/soybean-admin)、[LitheAdmin](https://github.com/tenianon/lithe-admin) | 部分前端视觉的灵感来源 |
| [Admin.Core.ZR](https://gitee.com/izory/ZrAdminNetCore)、[YuebonCore](https://gitee.com/yuebon/YuebonNetCore) | 部分后端功能的灵感来源 |
| [NaiveUI](https://github.com/tusen-ai/naive-ui) | 早期前端视图组件 |

## 许可证

[MIT](./LICENSE) © 2021-Present XiHanFun and contributors。XiHan.BasicApp 的 Logo、名称、界面视觉设计与原创视觉表达归作者所有。
