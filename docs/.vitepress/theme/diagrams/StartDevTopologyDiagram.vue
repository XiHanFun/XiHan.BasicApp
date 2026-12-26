<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="本机开发的进程与端口：浏览器只连 Vite 开发服务器，由它把接口路径代理到宿主；宿主必需 PostgreSQL，其余中间件配了绑定才连" :width="760" :min-width="610">
    <svg viewBox="0 0 760 300" role="img" aria-label="本机开发拓扑">
      <defs>
        <marker id="sdt-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="sdt-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 浏览器 -->
      <rect class="n" x="16" y="112" width="108" height="56" rx="8" />
      <text class="t bold c" x="70" y="136">浏览器</text>
      <text class="t3 c mono" x="70" y="154">localhost:9100</text>

      <!-- Vite -->
      <rect class="n-brand" x="158" y="100" width="150" height="80" rx="8" />
      <text class="t bold c" x="233" y="124">Vite 开发服务器</text>
      <text class="t2 c mono" x="233" y="144">pnpm dev  :9100</text>
      <text class="t3 c" x="233" y="164">frontend/</text>

      <!-- 宿主 -->
      <rect class="n-brand" x="346" y="84" width="176" height="112" rx="8" />
      <text class="t bold c mono" x="434" y="108">XiHan.BasicApp.Host</text>
      <text class="t2 c mono" x="434" y="130">HTTP  :9710</text>
      <text class="t2 c mono" x="434" y="150">gRPC  127.0.0.1:9711</text>
      <text class="t3 c" x="434" y="172">本地文件 App_Data/files</text>

      <!-- 中间件 -->
      <rect class="n" x="572" y="16" width="172" height="52" rx="8" />
      <text class="t bold c" x="658" y="38">PostgreSQL</text>
      <text class="t2 c" x="658" y="56">绑定 db，必需</text>

      <rect class="n-gray dash" x="572" y="80" width="172" height="52" rx="8" />
      <text class="t bold c" x="658" y="102">Redis</text>
      <text class="t2 c" x="658" y="120">绑定 cache，可选</text>

      <rect class="n-gray dash" x="572" y="144" width="172" height="52" rx="8" />
      <text class="t bold c" x="658" y="166">消息代理</text>
      <text class="t2 c" x="658" y="184">绑定 queue，可选</text>

      <rect class="n-gray dash" x="572" y="208" width="172" height="52" rx="8" />
      <text class="t bold c" x="658" y="230">Qdrant</text>
      <text class="t2 c" x="658" y="248">知识库向量库，可选</text>

      <!-- 后台页面里配置的外部服务 -->
      <rect class="n-soft" x="158" y="224" width="364" height="52" rx="8" />
      <text class="t2 c" x="340" y="246">邮件、短信、对象存储、群机器人、Telegram</text>
      <text class="t3 c" x="340" y="264">不用预装，在后台页面里配置</text>

      <!-- 连线 -->
      <line class="l-brand" x1="124" y1="140" x2="156" y2="140" marker-end="url(#sdt-ab)" />
      <line class="l-brand" x1="308" y1="140" x2="344" y2="140" marker-end="url(#sdt-ab)" />
      <text class="t3 c" x="326" y="132">代理</text>
      <path class="l-brand" d="M522 110 H546 V42 H570" marker-end="url(#sdt-ab)" />
      <path class="l dash" d="M522 120 H550 V106 H570" marker-end="url(#sdt-a)" />
      <path class="l dash" d="M522 160 H550 V170 H570" marker-end="url(#sdt-a)" />
      <path class="l dash" d="M522 180 H546 V234 H570" marker-end="url(#sdt-a)" />
      <line class="l dash" x1="434" y1="196" x2="434" y2="222" marker-end="url(#sdt-a)" />
    </svg>
  </DiagramFrame>
</template>
