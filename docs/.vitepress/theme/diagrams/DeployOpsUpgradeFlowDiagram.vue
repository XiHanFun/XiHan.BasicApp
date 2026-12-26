<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一次版本升级：读更新日志、备份、预览，再由一个节点持锁升级表结构；其他节点在这期间进入维护模式返回 503，升级完自动恢复；平台库升级失败即中断启动，只能还原备份回退" :width="860" :min-width="700">
    <svg viewBox="0 0 860 300" role="img" aria-label="版本升级的步骤与节点状态">
      <defs>
        <marker id="dops-ufd-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dops-ufd-ad" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-danger" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 准备 -->
      <rect class="zone" x="8" y="14" width="300" height="104" rx="8" />
      <text class="t3" x="18" y="30">升级前</text>
      <rect class="n" x="18" y="40" width="86" height="64" rx="6" />
      <text class="t2 bold c" x="61" y="64">读更新日志</text>
      <text class="t3 c" x="61" y="84">升级须知</text>
      <line class="l" x1="104" y1="72" x2="114" y2="72" marker-end="url(#dops-ufd-a)" />
      <rect class="n" x="116" y="40" width="86" height="64" rx="6" />
      <text class="t2 bold c" x="159" y="64">备份</text>
      <text class="t3 c" x="159" y="84">库与数据卷</text>
      <line class="l" x1="202" y1="72" x2="212" y2="72" marker-end="url(#dops-ufd-a)" />
      <rect class="n" x="214" y="40" width="86" height="64" rx="6" />
      <text class="t2 bold c mono" x="257" y="64">schema plan</text>
      <text class="t3 c" x="257" y="84">只读预览</text>

      <line class="l" x1="300" y1="72" x2="330" y2="72" marker-end="url(#dops-ufd-a)" />

      <!-- 执行升级的节点 -->
      <text class="t2 bold" x="336" y="30">执行升级的节点（新版本）</text>
      <rect class="n-brand" x="336" y="40" width="120" height="64" rx="6" />
      <text class="t2 bold c" x="396" y="62">拿升级锁</text>
      <text class="t3 c" x="396" y="82">版本台账 sys_version</text>
      <line class="l" x1="456" y1="72" x2="476" y2="72" marker-end="url(#dops-ufd-a)" />
      <rect class="n-brand" x="478" y="40" width="130" height="64" rx="6" />
      <text class="t2 bold c" x="543" y="62">执行脚本、补表补列</text>
      <text class="t3 c" x="543" y="82">平台库，再到租户库</text>
      <line class="l" x1="608" y1="72" x2="628" y2="72" marker-end="url(#dops-ufd-a)" />
      <rect class="n-green" x="630" y="40" width="100" height="64" rx="6" />
      <text class="t2 bold c" x="680" y="62">放锁、启动</text>
      <text class="t3 c" x="680" y="82">Ready 后监听</text>
      <line class="l" x1="730" y1="72" x2="750" y2="72" marker-end="url(#dops-ufd-a)" />
      <rect class="n-soft" x="752" y="40" width="100" height="64" rx="6" />
      <text class="t2 bold c" x="802" y="62">验证</text>
      <text class="t3 c" x="802" y="82">探针、页面、日志</text>

      <!-- 失败分支 -->
      <line class="l-danger" x1="543" y1="104" x2="543" y2="134" marker-end="url(#dops-ufd-ad)" />
      <rect class="n-danger" x="456" y="136" width="174" height="56" rx="6" />
      <text class="t2 bold c" x="543" y="158">平台库失败：中断启动</text>
      <text class="t3 c" x="543" y="178">修正后重试，或还原备份</text>
      <rect class="n-warn" x="640" y="136" width="212" height="56" rx="6" />
      <text class="t2 bold c" x="746" y="158">租户独立库失败：只停这个租户</text>
      <text class="t3 c" x="746" y="178">在版本管理里单独重试</text>

      <!-- 其他节点 -->
      <text class="t2 bold" x="12" y="226">同一个库上的其他节点</text>
      <rect class="n-gray" x="336" y="210" width="272" height="44" rx="6" />
      <text class="t2 bold c" x="472" y="228">维护模式：除健康检查外一律 503</text>
      <text class="t3 c" x="472" y="245">RUNTIME_UNAVAILABLE_003，Retry-After 30</text>
      <rect class="n-green" x="630" y="210" width="222" height="44" rx="6" />
      <text class="t2 bold c" x="741" y="228">锁放掉后自动恢复</text>
      <text class="t3 c" x="741" y="245">新启动的节点最多等 10 分钟</text>
      <line class="l dash" x1="336" y1="270" x2="852" y2="270" />
      <text class="t3" x="336" y="290">台账每 10 秒读一次；持锁节点中途退出，锁 30 分钟后失效，或在版本管理里手动释放</text>
    </svg>
  </DiagramFrame>
</template>
