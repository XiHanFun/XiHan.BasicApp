---
layout: home
title: 曦寒基础应用
titleTemplate: XiHan.BasicApp 文档

hero:
  name: 曦寒基础应用
  text: 超高颜值通用<br>中后台开发框架
  tagline: .NET 后端加 Vue 前端，权限、多租户、流程、报表都已做好，克隆下来就能接着写你的业务。
  image:
    src: /images/logo.png
    alt: 曦寒基础应用
  actions:
    - theme: brand
      text: 快速上手
      link: /start/quick-start

    - theme: alt
      text: 特色与功能
      link: /start/features

    - theme: alt
      text: 做第一个功能
      link: /tutorial/backend

features:
  - title: 一份契约，三种协议
    details: 后端只写一个操作类，按需发布成 HTTP 接口、gRPC 方法和给 AI 调用的 MCP 工具。
    link: /basics/operation
    linkText: 操作

  - title: 前端不手写接口
    details: 类型、调用函数和权限码都由后端导出的契约生成，前后端对不上时 CI 直接失败。
    link: /basics/contract
    linkText: 契约与请求

  - title: 一份定义出整页
    details: 列表页只写字段和操作，搜索、列设置、排序、导入导出、手机卡片都自动带上。
    link: /basics/list-page
    linkText: 列表页

  - title: 权限管到行和列
    details: 角色、拒绝、继承、限时委托之外，还能限定看哪些行、哪些列，再按条件收窄。
    link: /advanced/authorization
    linkText: 角色与授权

  - title: 流程、表单、报表、打印
    details: 四款设计器拖拽完成，自己的单据写一个处理类就能走审批。
    link: /mastery/workflow
    linkText: 工作流

  - title: AI 与插件
    details: 助手能查知识库、调用你授权的操作；插件在宿主进程之外运行，装卸不用重新发版。
    link: /mastery/ai
    linkText: AI 助手与知识库
---

<DocMap />
