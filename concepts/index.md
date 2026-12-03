来源：https://basicapp.docs.xihanfun.com/concepts/

# 概念总览

本站的概念页讲 BasicApp 这类多租户中后台应用会用到的应用层与部署层概念。每页先讲概念本身：是什么、解决什么问题、优缺点、适用场景，以及小型与大型项目各自怎么取舍；再对照源码说明本应用是怎么落地的，并链到本站的后端、前端与部署页面。

想直接动手的，看[新手路线](/guide/beginner)或[部署前准备](/deployment/prerequisites)；想弄清楚「为什么这样设计、换个规模该怎么选」的，从这里开始。

## 概念地图

<ConceptMapDiagram />

| 分组 | 页面 | 一句话 |
| --- | --- | --- |
| 应用形态 | [前后端分离开发](./frontend-backend-separation) | 前端与后端各自开发、构建、部署，靠接口契约协作；同源部署与跨域怎么选 |
| | [中后台应用](./admin-console) | 面向内部人员的管理系统长什么样：菜单、列表页、表单、权限码与审计 |
| | [多租户 SaaS](./multi-tenancy) | 一套系统服务多个租户：共享表、独立 schema、独立库三种隔离模型的取舍 |
| 身份与访问控制 | [JWT、OAuth 2.0 与 OIDC](./authentication) | 令牌怎么证明「你是谁」、怎么吊销；第三方登录与开放平台授权 |
| | [RBAC、ABAC 与数据权限](./access-control) | 「你能做什么、能看哪些数据、能看到哪些字段」分几层控制 |
| 实时通信 | [WebSocket 与 SignalR](./realtime) | 服务端怎样把消息推给浏览器；轮询、SSE、WebSocket 与 SignalR 的比较 |
| 部署运维 | [反向代理与负载均衡](./reverse-proxy) | 统一入口、按路径分发、多实例分流；转发头与真实客户端地址 |
| | [HTTPS 与证书](./https) | TLS 握手、证书链、ACME 自动签发、HSTS，以及 TLS 在哪里终止 |
| | [容器与编排](./containers) | 镜像、容器、卷、网络；Compose 与 Kubernetes 的定位，容器与虚拟机的区别 |
| | [集群与水平扩展](./cluster) | 从一个实例到多个实例：状态外置、分布式锁与选主、复制延迟 |
| | [配置中心与服务发现](./config-center) | 配置怎么分层、能不能热更新，什么时候才需要配置中心与服务发现 |

## 推荐阅读顺序

1. **先看应用是什么样**：前后端分离开发 → 中后台应用 → 多租户 SaaS。
2. **再看身份与权限**：先读 JWT、OAuth 2.0 与 OIDC（确认「你是谁」），再读 RBAC、ABAC 与数据权限（决定「你能做什么」）。
3. **需要实时功能时**：WebSocket 与 SignalR。
4. **准备上线时**：反向代理与负载均衡 → HTTPS 与证书 → 容器与编排；要多实例或不停机升级时，再读集群与水平扩展、配置中心与服务发现。

按角色挑着读也可以：

- **业务开发**：第 1、2 组，加上实时通信。
- **部署与运维**：部署运维一组，加上多租户 SaaS（租户独立库的开通与升级）和 JWT、OAuth 2.0 与 OIDC（密钥与第三方登录的回调地址）。

## 三站分工

XiHan 生态的三个文档站各管一层概念。本站只在需要时用一两句点到别站的概念，并链过去，不重复讲。

| 站点 | 负责的概念 | 从这里开始 |
| --- | --- | --- |
| 本站（BasicApp） | 应用形态、身份与访问控制、实时通信、部署运维 | 本页 |
| 开发框架站 | .NET、HTTP、gRPC、MCP、依赖注入、模块化、微内核、管道、DDD、CQRS、动态 API | [核心概念](https://framework.docs.xihanfun.com/getting-started/concepts) |
| 视图组件站 | Vue、React、Web Components、Headless、设计令牌、无障碍 | [架构总览](https://ui.docs.xihanfun.com/overview) |

本站页面里常会碰到的别站概念：

- 开发框架站：[依赖注入](https://framework.docs.xihanfun.com/startup/dependency-injection)、[执行管道](https://framework.docs.xihanfun.com/startup/pipeline)、[操作契约](https://framework.docs.xihanfun.com/web/operations)、[gRPC](https://framework.docs.xihanfun.com/protocols/grpc)、[MCP](https://framework.docs.xihanfun.com/protocols/mcp)
- 视图组件站：[三端共同约定](https://ui.docs.xihanfun.com/adapters/)、[设计令牌与主题](https://ui.docs.xihanfun.com/guide/theme)、[无障碍与键盘规格](https://ui.docs.xihanfun.com/guide/a11y)

## 和本站其他文档的关系

- 概念页讲「为什么、怎么选」；具体做法看[后端](/backend/introduction)、[前端](/frontend/introduction)与[部署](/deployment/prerequisites)各篇，配置键与缺省值查[配置参考](/configuration)。
- 按学习路线读，见[新手路线](/guide/beginner)、[二次开发路线](/guide/customization)与[大型项目路线](/guide/large-project)。
