---
layout: home
title: 曦寒基础应用
titleTemplate: XiHan.BasicApp 文档

hero:
  name: 曦寒基础应用
  text: 超高颜值通用<br>中后台开发框架
  tagline: 后端基于 XiHan.Framework，前端基于 XiHan.UI；一份操作契约同时发布为 HTTP、gRPC 与 MCP，内置多租户与多层授权。
  image:
    src: /images/logo.png
    alt: 曦寒基础应用
  actions:
    - theme: brand
      text: 快速开始
      link: /getting-started

    - theme: alt
      text: 应用简介
      link: /introduction

    - theme: alt
      text: 设计取舍
      link: /why

features:
  - title: 能力包 + 操作契约
    details: 每个业务能力是一个 IFeature，每个公开方法是一个 [Operation]；路由、OpenAPI、gRPC 方法与 MCP 工具都从同一份操作登记推导，不使用 Controller。
    link: /backend/introduction
    linkText: "了解架构"

  - title: 多租户
    details: 平台库实体不实现 IMultiTenant，租户库实体由框架仓储严格过滤并可随租户分库；租户 ID 是字符串，切换租户换令牌、整页重建。
    link: /backend/multi-tenancy
    linkText: "了解多租户"

  - title: 多层授权
    details: 授予来自框架 Security.Database，Deny、角色继承、限时委托、套餐门控与 ABAC 条件逐层收窄；数据范围与字段安全在查询与投影处显式套用。
    link: /backend/permission
    linkText: "了解权限模型"

  - title: 前端契约由后端生成
    details: 后端导出一份 openapi.json，前端生成类型、操作客户端、权限码与枚举；CI 重新生成后比对，不一致即失败。
    link: /frontend/request
    linkText: "了解契约层"

  - title: RFC 9457 错误与无信封响应
    details: 成功响应就是 DTO，失败是 application/problem+json；客户端只按 code 分支，本地化的 detail 直接展示。
    link: /api-guide
    linkText: "查看接口对接指南"

  - title: 结构约束由测试保证
    details: 包间层级、Expose 显式、权限码文法、匿名白名单、十种语言键集、XML 文档与框架版本锁定都由架构测试检查。
    link: /backend/development
    linkText: "了解开发流程"
---

<div class="bap-status">
<h2 class="bap-title">开始使用</h2>
<p class="bap-desc">按快速开始在本机起好 PostgreSQL 与 Redis，启动后端（开发环境自动建库、建表并写入种子），再启动前端。</p>
<div class="bap-actions">
<a class="bap-btn" href="/getting-started">快速开始</a>
<a class="bap-link" href="/changelog">更新日志</a>
</div>
<p class="bap-cred">开发环境初始账号 <code>superadmin</code> · 密码 <code>SuperAdmin@123</code>（<code>appsettings.Development.json</code> 配置，启动时写入）</p>
<h2 class="bap-title bap-subtitle">按目标选路线</h2>
<div class="bap-paths">
<a class="bap-path" href="/guide/beginner"><strong>新手路线</strong><span>克隆、起依赖、跑起来，再动手加一个业务功能</span></a>
<a class="bap-path" href="/guide/large-project"><strong>大型项目路线</strong><span>模块划分、多租户与数据隔离、性能与集群</span></a>
<a class="bap-path" href="/guide/customization"><strong>二次开发路线</strong><span>加能力包、加 CRUD、改主题、换数据库与存储、对接设计器</span></a>
<a class="bap-path" href="/deployment"><strong>部署上线</strong><span>单机 Compose、原生部署、多实例集群、配置中心与运维</span></a>
<a class="bap-path" href="/concepts/"><strong>概念</strong><span>前后端分离、多租户、访问控制、实时通信与部署运维的基础知识</span></a>
</div>
</div>

<style>
.bap-status {
  max-width: 1080px;
  margin: 96px auto 0;
  padding: 0 24px;
  text-align: center;
}
/* 选择器均带 .bap-status 前缀以覆盖 VitePress 默认的 .vp-doc h2 / a / p 样式 */
.bap-status h2.bap-title {
  font-size: 32px;
  line-height: 1.2;
  font-weight: 800;
  border-top: none;
  margin: 18px 0 14px;
  padding-top: 0;
  letter-spacing: -0.02em;
}
.bap-status p.bap-desc {
  max-width: 680px;
  margin: 0 auto 32px;
  color: var(--vp-c-text-2);
  line-height: 1.75;
}
.bap-status .bap-actions {
  display: flex;
  gap: 14px;
  justify-content: center;
  align-items: center;
  flex-wrap: wrap;
  margin: 36px 0 14px;
}
.bap-status a.bap-btn {
  display: inline-flex;
  align-items: center;
  padding: 12px 30px;
  border-radius: 999px;
  background: var(--vp-c-brand-1);
  color: #fff;
  font-weight: 600;
  text-decoration: none;
  transition: background 0.25s ease, transform 0.25s ease;
}
.bap-status a.bap-btn:hover {
  background: var(--vp-c-brand-2);
  color: #fff;
  transform: translateY(-2px);
}
.bap-status a.bap-link {
  display: inline-flex;
  align-items: center;
  padding: 12px 24px;
  border-radius: 999px;
  border: 1px solid var(--vp-c-divider);
  color: var(--vp-c-text-1);
  font-weight: 600;
  text-decoration: none;
  transition: border-color 0.25s ease, color 0.25s ease;
}
.bap-status a.bap-link:hover {
  border-color: var(--vp-c-brand-1);
  color: var(--vp-c-brand-1);
}
.bap-status p.bap-cred {
  margin-top: 8px;
  color: var(--vp-c-text-3);
  font-size: 13.5px;
}
.bap-status h2.bap-subtitle {
  margin-top: 72px;
  font-size: 24px;
}
.bap-status .bap-paths {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(200px, 1fr));
  gap: 16px;
  margin: 24px 0 0;
  text-align: start;
}
.bap-status a.bap-path {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding: 18px 20px;
  border: 1px solid var(--vp-c-divider);
  border-radius: 12px;
  background: var(--vp-c-bg-soft);
  color: var(--vp-c-text-1);
  text-decoration: none;
  transition: border-color 0.25s ease;
}
.bap-status a.bap-path:hover {
  border-color: var(--vp-c-brand-1);
}
.bap-status a.bap-path strong {
  font-size: 16px;
}
.bap-status a.bap-path span {
  color: var(--vp-c-text-2);
  font-size: 13.5px;
  line-height: 1.6;
}
@media (max-width: 640px) {
  .bap-status { margin-top: 64px; }
  .bap-status h2.bap-title { font-size: 26px; }
}
</style>
