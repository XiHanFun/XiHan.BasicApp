<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";

const stages = ["入口", "观测", "弹性", "认证", "租户", "授权", "校验", "幂等", "事务", "处理", "出口"];
</script>

<template>
  <DiagramFrame caption="一次调用的路径：各协议的请求先过宿主的 ASP.NET Core 中间件，由协议适配器建出调用上下文，再走同一条内核管道，在「处理」阶段执行能力包里的操作；作业与消息投递在进程内同样走这条管道；探针、接口文档、OAuth、第三方登录、实时 Hub 与入站 Webhook 端点绕过内核管道" :width="800" :min-width="640">
    <svg viewBox="0 0 800 420" role="img" aria-label="一次调用从协议入口到能力包">
      <defs>
        <marker id="acp-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="acp-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 协议入口 -->
      <rect class="n" x="16" y="20" width="140" height="40" rx="6" />
      <text class="t bold c m" x="86" y="40">HTTP /api</text>
      <rect class="n" x="16" y="72" width="140" height="40" rx="6" />
      <text class="t bold c m" x="86" y="92">gRPC</text>
      <rect class="n" x="16" y="124" width="140" height="40" rx="6" />
      <text class="t bold c m" x="86" y="144">MCP /mcp</text>
      <rect class="n" x="16" y="176" width="140" height="40" rx="6" />
      <text class="t bold c m" x="86" y="196">CloudEvents /events</text>

      <line class="l" x1="156" y1="40" x2="174" y2="40" marker-end="url(#acp-a)" />
      <line class="l" x1="156" y1="92" x2="174" y2="92" marker-end="url(#acp-a)" />
      <line class="l" x1="156" y1="144" x2="174" y2="144" marker-end="url(#acp-a)" />
      <line class="l" x1="156" y1="196" x2="174" y2="196" marker-end="url(#acp-a)" />

      <!-- ASP.NET Core 中间件 -->
      <rect class="n-soft" x="176" y="20" width="170" height="196" rx="8" />
      <text class="t bold c" x="261" y="46">ASP.NET Core 中间件</text>
      <text class="t2 c" x="261" y="76">转发头 · 安全响应头</text>
      <text class="t2 c" x="261" y="100">跨域 · 维护模式</text>
      <text class="t2 c" x="261" y="124">入站 Webhook 限流</text>
      <text class="t2 c" x="261" y="148">认证与授权（只给 Hub）</text>
      <text class="t2 c" x="261" y="172">开放接口请求体缓冲</text>
      <text class="t3 c mono" x="261" y="200">BasicAppHost.Map</text>

      <!-- 绕过内核管道 -->
      <rect class="n-gray dash" x="380" y="20" width="190" height="80" rx="8" />
      <text class="t bold c" x="475" y="44">绕过内核管道的端点</text>
      <text class="t2 c" x="475" y="66">探针 · 接口文档 · OAuth</text>
      <text class="t2 c" x="475" y="86">第三方登录 · Hub · Webhook</text>
      <line class="l dash" x1="346" y1="60" x2="378" y2="60" marker-end="url(#acp-a)" />

      <!-- 协议适配器 -->
      <rect class="n-brand" x="380" y="120" width="190" height="96" rx="8" />
      <text class="t bold c" x="475" y="146">协议适配器</text>
      <text class="t2 c" x="475" y="170">按路由找到操作、绑定载荷</text>
      <text class="t2 c" x="475" y="194">请求头转成调用上下文</text>
      <line class="l-brand" x1="346" y1="168" x2="378" y2="168" marker-end="url(#acp-ab)" />

      <!-- 进程内调用 -->
      <rect class="n-gray" x="600" y="120" width="184" height="96" rx="8" />
      <text class="t bold c" x="692" y="146">进程内发起的调用</text>
      <text class="t2 c" x="692" y="170">作业运行 · 消息投递</text>
      <text class="t2 c" x="692" y="194">命令行 invoke</text>

      <!-- 内核管道 -->
      <text class="t2 bold" x="16" y="314">内核管道：各协议共用同一条，阶段顺序固定</text>
      <g v-for="(stage, i) in stages" :key="stage">
        <rect :class="i === 9 ? 'n-green' : 'n-brand'" :x="16 + i * 70" y="256" width="64" height="36" rx="6" />
        <text class="t c m" :x="48 + i * 70" y="274">{{ stage }}</text>
      </g>
      <path class="l-brand" d="M475 216 V236 H48 V254" marker-end="url(#acp-ab)" />
      <path class="l dash" d="M692 216 V236 H478" />

      <!-- 操作与数据 -->
      <rect class="n-green" x="560" y="336" width="224" height="72" rx="8" />
      <text class="t bold c" x="672" y="356">能力包里的操作</text>
      <text class="t3 c mono" x="672" y="376">IOperation.HandleAsync</text>
      <text class="t3 c" x="672" y="396">作业、消息处理器同样在这一步执行</text>
      <line class="l-green" x1="678" y1="292" x2="678" y2="334" marker-end="url(#acp-a)" />

      <rect class="n" x="300" y="340" width="224" height="60" rx="8" />
      <text class="t bold c" x="412" y="364">仓储 · Queries</text>
      <text class="t2 c" x="412" y="386">Contracts 接口（跨包协作）</text>
      <line class="l" x1="560" y1="370" x2="526" y2="370" marker-end="url(#acp-a)" />

      <rect class="n" x="40" y="340" width="224" height="60" rx="8" />
      <text class="t bold c" x="152" y="364">数据库</text>
      <text class="t2 c" x="152" y="386">平台库 · 租户库</text>
      <line class="l" x1="300" y1="370" x2="266" y2="370" marker-end="url(#acp-a)" />
    </svg>
  </DiagramFrame>
</template>
