<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="请求链路：浏览器与第三方回调只经 Nginx 进来，静态资源由 Nginx 直接返回，后端路径同源转给宿主；关系库必需，其余中间件按配置接入；gRPC 与 CloudEvents 只给内网调用" :min-width="656">
    <svg viewBox="0 0 820 400" role="img" aria-label="部署后的请求链路">
      <defs>
        <marker id="dsrf-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dsrf-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 入口 -->
      <rect class="n" x="16" y="160" width="112" height="60" rx="8" />
      <text class="t bold c" x="72" y="186">浏览器</text>
      <text class="t2 c" x="72" y="207">管理端用户</text>

      <rect class="n" x="16" y="262" width="112" height="60" rx="8" />
      <text class="t bold c" x="72" y="288">第三方平台</text>
      <text class="t2 c" x="72" y="309">Webhook 回调</text>

      <!-- Nginx -->
      <rect class="n-brand" x="168" y="104" width="204" height="240" rx="10" />
      <text class="t bold c" x="270" y="128">Nginx</text>
      <text class="t2 c" x="270" y="147">TLS 终止 · HTTP/2</text>

      <rect class="n" x="182" y="160" width="176" height="52" rx="6" />
      <text class="t2 bold c" x="270" y="181">前端静态资源</text>
      <text class="t3 c" x="270" y="200">dist/，回退到 index.html</text>

      <rect class="n" x="182" y="222" width="176" height="108" rx="6" />
      <text class="t2 bold c" x="270" y="243">同源反向代理</text>
      <text class="t3 c mono" x="270" y="265">/api/   /hubs/</text>
      <text class="t3 c mono" x="270" y="285">/blobs/   /webhooks/</text>
      <text class="t3 c mono" x="270" y="305">/health/</text>

      <!-- 后端 -->
      <rect class="n" x="430" y="28" width="176" height="56" rx="8" />
      <text class="t2 bold c" x="518" y="51">内网调用方</text>
      <text class="t3 c" x="518" y="71">gRPC 9711 · /events</text>

      <rect class="n-brand" x="430" y="160" width="176" height="110" rx="8" />
      <text class="t bold c" x="518" y="186">后端宿主</text>
      <text class="t2 c mono" x="518" y="207">XiHan.BasicApp.Host</text>
      <text class="t3 c" x="518" y="229">HTTP 9710</text>
      <text class="t3 c" x="518" y="248">gRPC 9711（只听本机）</text>

      <rect class="n-soft" x="430" y="306" width="176" height="56" rx="8" />
      <text class="t2 bold c" x="518" y="329">数据目录</text>
      <text class="t3 c" x="518" y="349">文件 · 数据保护密钥 · blobs</text>

      <!-- 中间件 -->
      <rect class="n" x="660" y="28" width="144" height="54" rx="8" />
      <text class="t2 bold c" x="732" y="50">关系库（必需）</text>
      <text class="t3 c" x="732" y="70">PostgreSQL 缺省</text>

      <rect class="n-gray" x="660" y="100" width="144" height="50" rx="8" />
      <text class="t2 bold c" x="732" y="121">Redis（可选）</text>
      <text class="t3 c" x="732" y="139">共享缓存 · 推送背板</text>

      <rect class="n-gray" x="660" y="166" width="144" height="50" rx="8" />
      <text class="t2 bold c" x="732" y="187">RabbitMQ（可选）</text>
      <text class="t3 c" x="732" y="205">消息代理</text>

      <rect class="n-gray" x="660" y="232" width="144" height="50" rx="8" />
      <text class="t2 bold c" x="732" y="253">Qdrant（可选）</text>
      <text class="t3 c" x="732" y="271">知识库向量</text>

      <rect class="n-gray" x="660" y="298" width="144" height="50" rx="8" />
      <text class="t2 bold c" x="732" y="319">S3 兼容存储（可选）</text>
      <text class="t3 c" x="732" y="337">文件存储</text>

      <!-- 连线：入口 → Nginx → 后端 -->
      <line class="l-brand" x1="128" y1="190" x2="166" y2="190" marker-end="url(#dsrf-ab)" />
      <line class="l-brand" x1="128" y1="292" x2="166" y2="292" marker-end="url(#dsrf-ab)" />
      <line class="l-brand" x1="358" y1="250" x2="428" y2="250" marker-end="url(#dsrf-ab)" />
      <text class="t3 c" x="394" y="241">同源</text>

      <!-- 内网调用与数据目录 -->
      <line class="l dash" x1="518" y1="84" x2="518" y2="158" marker-end="url(#dsrf-a)" />
      <text class="t3" x="526" y="126">不经公网</text>
      <line class="l" x1="518" y1="270" x2="518" y2="304" marker-end="url(#dsrf-a)" />

      <!-- 后端 → 中间件 -->
      <path class="l" d="M606 200 H632 V55 H658" marker-end="url(#dsrf-a)" />
      <path class="l dash" d="M632 125 H658" marker-end="url(#dsrf-a)" />
      <path class="l dash" d="M632 191 H658" marker-end="url(#dsrf-a)" />
      <path class="l dash" d="M632 200 V323 H658" marker-end="url(#dsrf-a)" />
      <path class="l dash" d="M632 257 H658" marker-end="url(#dsrf-a)" />
    </svg>
  </DiagramFrame>
</template>
