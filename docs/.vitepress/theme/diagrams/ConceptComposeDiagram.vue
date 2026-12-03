<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="左：两个镜像都分两阶段构建，运行镜像里只有发布产物；右：docker compose 把数据库、一次性的 init、后端与前端放进同一个网络，浏览器只经前端的 Nginx 进入" :min-width="610">
    <svg viewBox="0 0 760 400" role="img" aria-label="本应用的镜像构建与 docker compose 编排">
      <defs>
        <marker id="ccp-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="ccp-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 左：镜像构建 -->
      <rect class="zone" x="10" y="12" width="290" height="378" rx="10" />
      <text class="t2 bold" x="24" y="34">镜像构建（两阶段）</text>

      <rect class="n" x="22" y="46" width="266" height="46" rx="6" />
      <text class="t2" x="34" y="65">构建阶段 · dotnet/sdk:10.0</text>
      <text class="t3" x="34" y="82">还原并 dotnet publish -c Release</text>
      <line class="l" x1="155" y1="92" x2="155" y2="110" marker-end="url(#ccp-a)" />
      <rect class="n-brand" x="22" y="112" width="266" height="64" rx="6" />
      <text class="t2" x="34" y="131">运行阶段 · dotnet/aspnet:10.0</text>
      <text class="t3" x="34" y="148">只拷发布产物，以非 root 用户 app 运行</text>
      <text class="t3" x="34" y="165">监听 9710，可写数据都在卷 /app/data</text>
      <line class="l" x1="155" y1="176" x2="155" y2="194" marker-end="url(#ccp-a)" />
      <rect class="n-green" x="22" y="196" width="266" height="46" rx="6" />
      <text class="t2" x="34" y="215">推版本标签时发布后端镜像</text>
      <text class="t3 mono" x="34" y="233">ghcr.io/xihanfun/xihan-basicapp</text>

      <rect class="n" x="22" y="264" width="266" height="46" rx="6" />
      <text class="t2" x="34" y="283">构建阶段 · node:24-alpine</text>
      <text class="t3" x="34" y="300">安装依赖并 pnpm build</text>
      <line class="l" x1="155" y1="310" x2="155" y2="328" marker-end="url(#ccp-a)" />
      <rect class="n-brand" x="22" y="330" width="266" height="48" rx="6" />
      <text class="t2" x="34" y="349">运行阶段 · nginx:1.29-alpine</text>
      <text class="t3" x="34" y="366">托管构建产物，反代后端路径</text>

      <!-- 右：compose -->
      <rect class="n-soft" x="560" y="12" width="176" height="34" rx="6" />
      <text class="t2 c m" x="648" y="29">浏览器</text>
      <line class="l-brand" x1="648" y1="46" x2="648" y2="94" marker-end="url(#ccp-ab)" />
      <text class="t3" x="656" y="74">宿主机 8080 端口</text>

      <rect class="zone" x="320" y="62" width="430" height="328" rx="10" />
      <text class="t2 bold" x="334" y="84">Compose 网络 172.30.0.0/24</text>

      <rect class="n-brand" x="546" y="96" width="190" height="64" rx="6" />
      <text class="t2 bold" x="558" y="116">frontend · Nginx</text>
      <text class="t3" x="558" y="134">/ 托管页面</text>
      <text class="t3" x="558" y="150">/api、/hubs 等反代到后端</text>

      <line class="l-brand" x1="648" y1="160" x2="648" y2="194" marker-end="url(#ccp-ab)" />
      <text class="t3 mono" x="656" y="182">backend:9710</text>

      <rect class="n" x="546" y="196" width="190" height="64" rx="6" />
      <text class="t2 bold" x="558" y="216">backend · 9710</text>
      <text class="t3" x="558" y="234">卷 backend-data → /app/data</text>
      <text class="t3" x="558" y="250">init 成功退出后才启动</text>

      <line class="l" x1="546" y1="228" x2="520" y2="228" marker-end="url(#ccp-a)" />

      <rect class="n-green" x="334" y="196" width="184" height="64" rx="6" />
      <text class="t2 bold" x="346" y="216">db</text>
      <text class="t3 mono" x="372" y="216">postgres:19-alpine</text>
      <text class="t3" x="346" y="234">卷 db-data</text>
      <text class="t3" x="346" y="250">pg_isready 健康检查</text>

      <rect class="n-warn" x="334" y="296" width="184" height="80" rx="6" />
      <text class="t2 bold" x="346" y="316">init（一次性）</text>
      <text class="t3 mono" x="346" y="334">schema upgrade &amp;&amp; seed</text>
      <text class="t3" x="346" y="350">等 db 健康后运行，完成即退出</text>
      <text class="t3" x="346" y="366">与 backend 同一个镜像与数据卷</text>
      <line class="l" x1="426" y1="296" x2="426" y2="262" marker-end="url(#ccp-a)" />

      <rect class="n-gray dash" x="546" y="296" width="190" height="80" rx="6" />
      <text class="t2 bold" x="558" y="316">可选服务（已注释）</text>
      <text class="t3" x="558" y="334">redis、rabbitmq</text>
      <text class="t3" x="558" y="350">qdrant、coturn</text>
      <text class="t3" x="558" y="366">打开后补上对应的连接配置</text>
    </svg>
  </DiagramFrame>
</template>
