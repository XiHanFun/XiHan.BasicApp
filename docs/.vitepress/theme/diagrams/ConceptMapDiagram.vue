<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="本站的概念页分四组，箭头是推荐的阅读顺序；最下面两块由开发框架站与视图组件站负责，本站只点到为止并链过去" :min-width="610">
    <svg viewBox="0 0 760 420" role="img" aria-label="本站概念地图与三站分工">
      <defs>
        <marker id="cmap-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 应用形态 -->
      <rect class="zone" x="10" y="10" width="740" height="92" rx="10" />
      <text class="t2 bold" x="24" y="30">应用形态</text>
      <rect class="n-brand" x="30" y="40" width="200" height="50" rx="6" />
      <text class="t2 bold c" x="130" y="60">前后端分离开发</text>
      <text class="t3 c" x="130" y="78">契约、同源与跨域</text>
      <line class="l" x1="230" y1="65" x2="278" y2="65" marker-end="url(#cmap-a)" />
      <rect class="n-brand" x="280" y="40" width="200" height="50" rx="6" />
      <text class="t2 bold c" x="380" y="60">中后台应用</text>
      <text class="t3 c" x="380" y="78">菜单、列表页与权限码</text>
      <line class="l" x1="480" y1="65" x2="528" y2="65" marker-end="url(#cmap-a)" />
      <rect class="n-brand" x="530" y="40" width="200" height="50" rx="6" />
      <text class="t2 bold c" x="630" y="60">多租户 SaaS</text>
      <text class="t3 c" x="630" y="78">隔离模型与租户解析</text>

      <!-- 身份与访问控制 -->
      <rect class="zone" x="10" y="118" width="480" height="92" rx="10" />
      <text class="t2 bold" x="24" y="138">身份与访问控制</text>
      <rect class="n-green" x="30" y="148" width="200" height="50" rx="6" />
      <text class="t2 bold c" x="130" y="168">JWT、OAuth 2.0 与 OIDC</text>
      <text class="t3 c" x="130" y="186">令牌、会话与第三方登录</text>
      <line class="l" x1="230" y1="173" x2="268" y2="173" marker-end="url(#cmap-a)" />
      <rect class="n-green" x="270" y="148" width="200" height="50" rx="6" />
      <text class="t2 bold c" x="370" y="168">RBAC、ABAC 与数据权限</text>
      <text class="t3 c" x="370" y="186">角色、条件、数据范围与字段</text>

      <!-- 实时通信 -->
      <rect class="zone" x="506" y="118" width="244" height="92" rx="10" />
      <text class="t2 bold" x="520" y="138">实时通信</text>
      <rect class="n-purple" x="530" y="148" width="200" height="50" rx="6" />
      <text class="t2 bold c" x="630" y="168">WebSocket 与 SignalR</text>
      <text class="t3 c" x="630" y="186">推送、背板与会话粘滞</text>

      <!-- 部署运维 -->
      <rect class="zone" x="10" y="226" width="740" height="92" rx="10" />
      <text class="t2 bold" x="24" y="246">部署运维</text>
      <rect class="n-warn" x="24" y="256" width="128" height="50" rx="6" />
      <text class="t2 bold c" x="88" y="276">反向代理与负载均衡</text>
      <text class="t3 c" x="88" y="294">转发头与健康检查</text>
      <line class="l" x1="152" y1="281" x2="168" y2="281" marker-end="url(#cmap-a)" />
      <rect class="n-warn" x="170" y="256" width="128" height="50" rx="6" />
      <text class="t2 bold c" x="234" y="276">HTTPS 与证书</text>
      <text class="t3 c" x="234" y="294">TLS、ACME 与 HSTS</text>
      <line class="l" x1="298" y1="281" x2="314" y2="281" marker-end="url(#cmap-a)" />
      <rect class="n-warn" x="316" y="256" width="128" height="50" rx="6" />
      <text class="t2 bold c" x="380" y="276">容器与编排</text>
      <text class="t3 c" x="380" y="294">镜像、卷与 Compose</text>
      <line class="l" x1="444" y1="281" x2="460" y2="281" marker-end="url(#cmap-a)" />
      <rect class="n-warn" x="462" y="256" width="128" height="50" rx="6" />
      <text class="t2 bold c" x="526" y="276">集群与水平扩展</text>
      <text class="t3 c" x="526" y="294">状态外置与选主</text>
      <line class="l" x1="590" y1="281" x2="606" y2="281" marker-end="url(#cmap-a)" />
      <rect class="n-warn" x="608" y="256" width="128" height="50" rx="6" />
      <text class="t2 bold c" x="672" y="276">配置中心与服务发现</text>
      <text class="t3 c" x="672" y="294">配置分层与热更新</text>

      <!-- 别站负责 -->
      <rect class="n-gray dash" x="10" y="336" width="365" height="74" rx="8" />
      <text class="t2 bold" x="24" y="356">开发框架站负责</text>
      <text class="t3" x="24" y="376">.NET、HTTP、gRPC、MCP、依赖注入、模块化</text>
      <text class="t3" x="24" y="394">微内核、管道、DDD、CQRS、动态 API</text>

      <rect class="n-gray dash" x="385" y="336" width="365" height="74" rx="8" />
      <text class="t2 bold" x="399" y="356">视图组件站负责</text>
      <text class="t3" x="399" y="376">Vue、React、Web Components、Headless</text>
      <text class="t3" x="399" y="394">设计令牌、无障碍</text>
    </svg>
  </DiagramFrame>
</template>
