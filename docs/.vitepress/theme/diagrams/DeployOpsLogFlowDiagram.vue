<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="后端的三路日志：运行日志写控制台、由容器或 systemd 收走；审计日志经内存队列分批写进按月分表、在系统日志菜单里查；遥测日志只在配了 OTLP 端点时导出" :width="820" :min-width="660">
    <svg viewBox="0 0 820 306" role="img" aria-label="日志的来源、通道与落点">
      <defs>
        <marker id="dops-lfd-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dops-lfd-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 列标题 -->
      <text class="t2 bold c" x="100" y="24">来源（后端进程）</text>
      <text class="t2 bold c" x="310" y="24">通道</text>
      <text class="t2 bold c" x="525" y="24">落点</text>
      <text class="t2 bold c" x="730" y="24">查看</text>

      <!-- 运行日志 -->
      <rect class="n-brand" x="20" y="44" width="160" height="56" rx="6" />
      <text class="t bold c" x="100" y="64">运行日志</text>
      <text class="t3 c" x="100" y="84">框架、模块、SQL 诊断</text>
      <line class="l-brand" x1="180" y1="72" x2="223" y2="72" marker-end="url(#dops-lfd-ab)" />
      <rect class="n" x="225" y="44" width="170" height="56" rx="6" />
      <text class="t bold c" x="310" y="64">控制台</text>
      <text class="t3 c" x="310" y="84">stdout；命令模式全写 stderr</text>
      <line class="l-brand" x1="395" y1="72" x2="438" y2="72" marker-end="url(#dops-lfd-ab)" />
      <rect class="n" x="440" y="44" width="170" height="56" rx="6" />
      <text class="t bold c" x="525" y="64">容器日志 / journald</text>
      <text class="t3 c" x="525" y="84">docker logs、journalctl</text>
      <line class="l-brand" x1="610" y1="72" x2="653" y2="72" marker-end="url(#dops-lfd-ab)" />
      <rect class="n-soft" x="655" y="44" width="150" height="56" rx="6" />
      <text class="t bold c" x="730" y="64">采集、检索、告警</text>
      <text class="t3 c" x="730" y="84">按关键字与类别</text>

      <!-- 审计日志 -->
      <rect class="n-green" x="20" y="124" width="160" height="56" rx="6" />
      <text class="t bold c" x="100" y="144">审计日志</text>
      <text class="t3 c" x="100" y="164">访问、登录、异常、变更……</text>
      <line class="l" x1="180" y1="152" x2="223" y2="152" marker-end="url(#dops-lfd-a)" />
      <rect class="n" x="225" y="124" width="170" height="56" rx="6" />
      <text class="t bold c" x="310" y="144">内存队列</text>
      <text class="t3 c" x="310" y="164">满 200 条或每秒落一批</text>
      <line class="l" x1="395" y1="152" x2="438" y2="152" marker-end="url(#dops-lfd-a)" />
      <rect class="n" x="440" y="124" width="170" height="56" rx="6" />
      <text class="t bold c" x="525" y="144">平台库与租户库</text>
      <text class="t3 c mono" x="525" y="164">sys_*_log_yyyyMM01</text>
      <line class="l" x1="610" y1="152" x2="653" y2="152" marker-end="url(#dops-lfd-a)" />
      <rect class="n-soft" x="655" y="124" width="150" height="56" rx="6" />
      <text class="t bold c" x="730" y="144">系统日志菜单</text>
      <text class="t3 c" x="730" y="164">按 trace-id 串时间线</text>

      <!-- 遥测日志 -->
      <rect class="n-purple" x="20" y="204" width="160" height="56" rx="6" />
      <text class="t bold c" x="100" y="224">遥测日志信号</text>
      <text class="t3 c" x="100" y="244">与追踪、指标同一出口</text>
      <line class="l dash" x1="180" y1="232" x2="223" y2="232" marker-end="url(#dops-lfd-a)" />
      <rect class="n" x="225" y="204" width="170" height="56" rx="6" />
      <text class="t bold c" x="310" y="224">OTLP 导出</text>
      <text class="t3 c" x="310" y="244">配了端点才发</text>
      <line class="l dash" x1="395" y1="232" x2="438" y2="232" marker-end="url(#dops-lfd-a)" />
      <rect class="n" x="440" y="204" width="170" height="56" rx="6" />
      <text class="t bold c" x="525" y="224">Collector</text>
      <text class="t3 c" x="525" y="244">或其他可观测性后端</text>
      <line class="l dash" x1="610" y1="232" x2="653" y2="232" marker-end="url(#dops-lfd-a)" />
      <rect class="n-soft" x="655" y="204" width="150" height="56" rx="6" />
      <text class="t bold c" x="730" y="224">日志与追踪关联</text>
      <text class="t3 c" x="730" y="244">同一个 trace-id</text>

      <!-- 保留清理 -->
      <text class="t3 c" x="525" y="282">保留清理：每天 UTC 03:00 删除早于保留期的行</text>
      <text class="t3 c" x="525" y="296">缺省保留 180 天</text>
    </svg>
  </DiagramFrame>
</template>
