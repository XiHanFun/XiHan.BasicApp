<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="按现象分流：起不来看最后一条致命日志，连不上先看是否已开始监听，请求报错按状态码与错误码，功能异常看健康状态" :min-width="700">
    <svg viewBox="0 0 860 300" role="img" aria-label="故障排查的分流">
      <defs>
        <marker id="dops-ttd-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 起点 -->
      <rect class="n-brand" x="12" y="126" width="130" height="48" rx="6" />
      <text class="t bold c m" x="77" y="150">出了什么问题</text>

      <!-- 分支连线 -->
      <path class="l" d="M142 150 H166 V44 H188" marker-end="url(#dops-ttd-a)" />
      <path class="l" d="M166 150 V112 H188" marker-end="url(#dops-ttd-a)" />
      <path class="l" d="M166 150 V188 H188" marker-end="url(#dops-ttd-a)" />
      <path class="l" d="M166 150 V256 H188" marker-end="url(#dops-ttd-a)" />

      <!-- 现象 -->
      <rect class="n-danger" x="190" y="20" width="180" height="48" rx="6" />
      <text class="t2 bold c m" x="280" y="44">进程起不来、反复重启</text>
      <rect class="n-warn" x="190" y="88" width="180" height="48" rx="6" />
      <text class="t2 bold c m" x="280" y="112">端口连不上、探针失败</text>
      <rect class="n" x="190" y="164" width="180" height="48" rx="6" />
      <text class="t2 bold c m" x="280" y="188">页面能开，但请求报错</text>
      <rect class="n-gray" x="190" y="232" width="180" height="48" rx="6" />
      <text class="t2 bold c m" x="280" y="256">部分功能异常或变慢</text>

      <line class="l" x1="370" y1="44" x2="396" y2="44" marker-end="url(#dops-ttd-a)" />
      <line class="l" x1="370" y1="112" x2="396" y2="112" marker-end="url(#dops-ttd-a)" />
      <line class="l" x1="370" y1="188" x2="396" y2="188" marker-end="url(#dops-ttd-a)" />
      <line class="l" x1="370" y1="256" x2="396" y2="256" marker-end="url(#dops-ttd-a)" />

      <!-- 下一步 -->
      <rect class="n-soft" x="398" y="20" width="450" height="48" rx="6" />
      <text class="t2 bold" x="412" y="39">看最后一条 crit 或 Unhandled exception</text>
      <text class="t3" x="412" y="57">配置写错、依赖连不上、表结构升级失败，各有固定的关键字</text>
      <rect class="n-soft" x="398" y="88" width="450" height="48" rx="6" />
      <text class="t2 bold" x="412" y="107">还没开始监听，或者路不通</text>
      <text class="t3" x="412" y="125">升级与等锁期间不监听；再查监听地址、端口映射与反向代理的转发</text>
      <rect class="n-soft" x="398" y="164" width="450" height="48" rx="6" />
      <text class="t2 bold" x="412" y="183">按状态码与错误码分流</text>
      <text class="t3" x="412" y="201">401 认证、403 授权、413 代理的上传上限、429 限流、503 维护模式或依赖不可用</text>
      <rect class="n-soft" x="398" y="232" width="450" height="48" rx="6" />
      <text class="t2 bold" x="412" y="251">看 /health/ready 的 state</text>
      <text class="t3" x="412" y="269">Degraded 时到服务监控页找降级的健康项，再看慢 SQL 与 warn 日志</text>
    </svg>
  </DiagramFrame>
</template>
