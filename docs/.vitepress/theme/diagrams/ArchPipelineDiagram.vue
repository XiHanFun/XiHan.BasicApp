<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";

interface Step {
  /** 中间件类名去掉 Middleware 后缀 */
  name: string;
  /** 登记它的包；框架内置的不写 */
  owner?: string;
  /** 操作本身 */
  handler?: boolean;
}

interface Stage {
  label: string;
  english: string;
  steps: Step[];
  note?: string;
}

// 顺序取自 `XiHan.BasicApp.Host -- pipeline` 的实际输出（全部可选模块开着）
const stages: Stage[] = [
  { label: "入口", english: "Ingress", steps: [], note: "内核自己完成：协议归一化、大小限制、构造调用上下文" },
  { label: "观测", english: "Observe", steps: [{ name: "Observe" }, { name: "Audit" }, { name: "AuditLog", owner: "Auditing" }] },
  { label: "弹性", english: "Resilience", steps: [{ name: "Deadline" }, { name: "Resilience" }] },
  { label: "认证", english: "Authenticate", steps: [{ name: "Authentication" }, { name: "SessionGate", owner: "Identity" }, { name: "RequestSigning", owner: "OpenPlatform" }] },
  { label: "租户", english: "Tenant", steps: [{ name: "TenantResolution" }, { name: "AccessPolicy", owner: "Access" }, { name: "TenantSchemaGate", owner: "Runtime" }] },
  { label: "授权", english: "Authorize", steps: [{ name: "ApiCredentialRateLimit", owner: "OpenPlatform" }, { name: "Authorization" }, { name: "PermissionCondition", owner: "Access" }, { name: "StepUpRule", owner: "Access" }] },
  { label: "校验", english: "Validate", steps: [{ name: "Validation" }] },
  { label: "幂等", english: "Idempotency", steps: [{ name: "Idempotency" }] },
  {
    label: "事务",
    english: "Transaction",
    steps: [
      { name: "AiProviderCatalog", owner: "AI" },
      { name: "PublishProgress", owner: "Notification" },
      { name: "BroadcastDispatch", owner: "Notification" },
      { name: "PluginReconcile", owner: "Plugins" },
      { name: "RealtimeDispatch", owner: "Realtime" },
      { name: "CacheInvalidation", owner: "Runtime" },
      { name: "AuditorStamp", owner: "Runtime" },
      { name: "AmbientInvocation", owner: "Runtime" },
      { name: "UnitOfWork" },
    ],
  },
  { label: "处理", english: "Handle", steps: [{ name: "FieldSecurity", owner: "Access" }, { name: "操作 HandleAsync", handler: true }] },
  { label: "出口", english: "Egress", steps: [], note: "内核自己完成：结果与错误翻译、写回传播字段" },
];
</script>

<template>
  <DiagramFrame caption="内核管道的实际顺序：从上到下逐阶段执行，同一阶段内从左到右；灰色是框架内置，品牌色是 BasicApp 各包登记的（标出所属包），名字省略了 Middleware 后缀。调用返回时按相反顺序依次退出" :min-width="600">
    <div class="apl-legend">
      <span class="xd-tag">框架内置</span>
      <span class="xd-tag is-brand">BasicApp 登记</span>
      <span class="apl-hint">进入内核之前，宿主的 ASP.NET Core 中间件已经执行完（见上文）</span>
    </div>
    <div v-for="stage in stages" :key="stage.english" class="xd-layer">
      <div class="xd-layer-label">{{ stage.label }}<small>{{ stage.english }}</small></div>
      <div class="apl-steps">
        <template v-for="(step, i) in stage.steps" :key="step.name">
          <span v-if="i > 0" class="apl-sep" aria-hidden="true">→</span>
          <span v-if="step.handler" class="xd-node is-green apl-step"><strong>{{ step.name }}</strong></span>
          <span v-else-if="step.owner" class="xd-tag is-brand apl-step">{{ step.name }}<em>{{ step.owner }}</em></span>
          <span v-else class="xd-tag apl-step">{{ step.name }}</span>
        </template>
        <span v-if="stage.note" class="apl-hint">{{ stage.note }}</span>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.apl-legend {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  margin-bottom: 12px;
}

.xd-layer + .xd-layer {
  margin-top: 6px;
}

.apl-steps {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px;
  padding: 6px 0;
}

.apl-step {
  margin: 0;
  font-family: var(--vp-font-family-mono);
}

.apl-step em {
  margin-left: 6px;
  color: var(--vp-c-text-2);
  font-family: var(--vp-font-family-base);
  font-size: 11px;
  font-style: normal;
}

.xd-node.apl-step {
  flex: 0 0 auto;
  padding: 2px 10px;
  font-family: var(--vp-font-family-base);
}

.apl-sep {
  color: var(--vp-c-text-3);
  font-size: 12px;
}

.apl-hint {
  color: var(--vp-c-text-2);
  font-size: 12px;
}
</style>
