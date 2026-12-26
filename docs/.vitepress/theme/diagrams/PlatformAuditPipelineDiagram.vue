<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="日志怎么写：调用结束时按最终结果分发到各类日志，只进有界队列、不加入调用的事务；后台按「日志类型 × 租户」攒批落到月表。操作日志由框架自己落库。各类日志都带同一个 trace-id，链路追踪据此串起来" :width="900" :min-width="720">
    <svg viewBox="0 0 900 440" role="img" aria-label="审计日志的写入流程">
      <defs>
        <marker id="pap-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pap-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pap-ad" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-danger" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 调用 -->
      <rect class="zone" x="16" y="16" width="300" height="300" rx="10" />
      <text class="t2" x="30" y="36">一次调用（内核管道）</text>

      <rect class="n" x="30" y="50" width="272" height="52" rx="8" />
      <text class="t bold c" x="166" y="72">框架 AuditMiddleware</text>
      <text class="t3 c" x="166" y="90">标了 audited 的操作记操作审计</text>

      <rect class="n-brand" x="30" y="114" width="272" height="52" rx="8" />
      <text class="t bold c" x="166" y="136">AuditLogMiddleware</text>
      <text class="t3 c" x="166" y="154">Observe 阶段，在框架审计中间件里面</text>

      <rect class="n-soft" x="30" y="180" width="272" height="122" rx="8" />
      <text class="t2 bold" x="44" y="200">调用里登记的条目（AddAuditLog）</text>
      <text class="t3" x="44" y="222">登录：Identity，成败都记</text>
      <text class="t3" x="44" y="240">权限变更：Access、Tenancy，成功才记</text>
      <text class="t3" x="44" y="258">条件命中：访问策略与权限条件</text>
      <text class="t3" x="44" y="276">开放接口：OpenPlatform 验签</text>
      <text class="t3" x="44" y="294">数据变更：仓储写入，成功才记</text>

      <line class="l" x1="166" y1="102" x2="166" y2="112" />
      <line class="l" x1="166" y1="166" x2="166" y2="178" />

      <!-- 出站 -->
      <rect class="n-soft" x="30" y="334" width="272" height="52" rx="8" />
      <text class="t bold c" x="166" y="356">具名 HttpClient</text>
      <text class="t3 c mono" x="166" y="374">.AddOutboundCallLog()</text>

      <!-- 队列 -->
      <rect class="n-brand" x="370" y="150" width="200" height="88" rx="8" />
      <text class="t bold c" x="470" y="174">有界队列（进程内）</text>
      <text class="t2 c mono" x="470" y="196">QueueCapacity</text>
      <text class="t3 c" x="470" y="216">不阻塞调用、不进事务</text>

      <path class="l-brand" d="M302 140 H340 Q346 140 346 146 V186 H368" marker-end="url(#pap-ab)" />
      <text class="t3" x="322" y="132">访问、异常</text>
      <line class="l-brand" x1="302" y1="230" x2="368" y2="230" marker-end="url(#pap-ab)" />
      <path class="l-brand" d="M302 360 H340 Q346 360 346 354 V236" />
      <text class="t3" x="30" y="404">出站调用：调用里发起的随这次调用，调用外的落平台一侧</text>

      <!-- 丢弃 -->
      <rect class="n-danger" x="380" y="282" width="180" height="48" rx="8" />
      <text class="t2 c" x="470" y="302">满了丢弃新到的</text>
      <text class="t3 c" x="470" y="320">计数，10 秒记一条警告</text>
      <line class="l-danger dash" x1="470" y1="238" x2="470" y2="280" marker-end="url(#pap-ad)" />

      <!-- 批量写 -->
      <rect class="n" x="620" y="150" width="264" height="88" rx="8" />
      <text class="t bold c" x="752" y="174">后台批量写入</text>
      <text class="t3 c" x="752" y="196">攒够 BatchSize 或到 FlushIntervalSeconds</text>
      <text class="t3 c" x="752" y="216">按「日志类型 × 租户」分组，一组一个事务</text>
      <line class="l-brand" x1="570" y1="194" x2="618" y2="194" marker-end="url(#pap-ab)" />

      <!-- 库 -->
      <rect class="n-green" x="620" y="276" width="264" height="70" rx="8" />
      <text class="t bold c" x="752" y="298">租户库的月表</text>
      <text class="t2 c mono" x="752" y="318">sys_access_log_20261201 …</text>
      <text class="t3 c" x="752" y="336">平台一侧租户列为 platform</text>
      <line class="l" x1="752" y1="238" x2="752" y2="274" marker-end="url(#pap-a)" />

      <rect class="n" x="620" y="50" width="264" height="52" rx="8" />
      <text class="t bold c" x="752" y="72">操作审计表 audit_record</text>
      <text class="t3 c" x="752" y="90">框架 Auditing.Database 自己落库</text>
      <path class="l" d="M302 70 H618" marker-end="url(#pap-a)" />

      <text class="t3" x="30" y="428">各类日志都记 trace-id、用户、会话与客户端地址，traces.timeline 按其中一项串成时间线</text>
    </svg>
  </DiagramFrame>
</template>
