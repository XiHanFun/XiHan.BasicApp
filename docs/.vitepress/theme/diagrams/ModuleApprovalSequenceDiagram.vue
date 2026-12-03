<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="审批业务接入的时序：发起与单据写入在同一事务里；办理前先问业务；走到带结论的结束节点时在同一事务里回写单据，提交后再发公开事件" :min-width="640">
    <svg viewBox="0 0 780 470" role="img" aria-label="审批业务接入时序">
      <defs>
        <marker id="mas-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mas-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mas-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 参与方 -->
      <rect class="n-brand" x="40" y="16" width="120" height="40" rx="8" />
      <text class="t bold c m" x="100" y="36">业务包（单据）</text>
      <rect class="n" x="230" y="16" width="140" height="40" rx="8" />
      <text class="t bold c m" x="300" y="36">Workflow 包</text>
      <rect class="n" x="430" y="16" width="140" height="40" rx="8" />
      <text class="t bold c m" x="500" y="36">框架工作流引擎</text>
      <rect class="n" x="620" y="16" width="120" height="40" rx="8" />
      <text class="t bold c m" x="680" y="36">审批人</text>

      <line class="l dash" x1="100" y1="56" x2="100" y2="428" />
      <line class="l dash" x1="300" y1="56" x2="300" y2="448" />
      <line class="l dash" x1="500" y1="56" x2="500" y2="428" />
      <line class="l dash" x1="680" y1="56" x2="680" y2="428" />

      <!-- 事务一 -->
      <rect class="zone" x="16" y="68" width="748" height="140" rx="8" />
      <text class="t3" x="108" y="84">事务一：提交单据并发起</text>
      <line class="l-brand" x1="100" y1="104" x2="298" y2="104" marker-end="url(#mas-ab)" />
      <text class="t3 c mono" x="200" y="98">StartAsync</text>
      <text class="t3 c" x="200" y="118">业务码、单据 ID、标题、变量</text>
      <line class="l-brand" x1="300" y1="140" x2="498" y2="140" marker-end="url(#mas-ab)" />
      <text class="t3 c" x="400" y="134">没有定义即按缺省定义建并发布</text>
      <text class="t3 c" x="400" y="154">关联 ID = 单据 ID</text>
      <rect class="n-soft" x="440" y="166" width="120" height="30" rx="6" />
      <text class="t3 c m" x="500" y="181">首个用户任务建待办</text>

      <line class="l dash" x1="500" y1="222" x2="678" y2="222" marker-end="url(#mas-a)" />
      <text class="t3 c" x="590" y="216">提交后发待办通知</text>

      <!-- 事务二 -->
      <rect class="zone" x="16" y="240" width="748" height="184" rx="8" />
      <text class="t3" x="108" y="256">事务二：办理到结论</text>
      <line class="l-brand" x1="680" y1="276" x2="302" y2="276" marker-end="url(#mas-ab)" />
      <text class="t3 c mono" x="590" y="270">tasks.complete</text>
      <text class="t3 c" x="590" y="290">结论与意见</text>
      <line class="l" x1="300" y1="310" x2="102" y2="310" marker-end="url(#mas-a)" />
      <text class="t3 c mono" x="200" y="304">OnTaskCompletingAsync</text>
      <text class="t3 c" x="200" y="324">办理前校验，不过即待办保留</text>
      <line class="l-brand" x1="300" y1="344" x2="498" y2="344" marker-end="url(#mas-ab)" />
      <text class="t3 c" x="400" y="338">消费书签，推进波次</text>
      <line class="l" x1="500" y1="372" x2="302" y2="372" marker-end="url(#mas-a)" />
      <text class="t3 c" x="400" y="366">走到带结论的结束节点</text>
      <line class="l-green" x1="300" y1="400" x2="102" y2="400" marker-end="url(#mas-ag)" />
      <text class="t3 c mono" x="200" y="394">OnOutcomeAsync</text>
      <text class="t3 c" x="200" y="414">同事务回写，失败即结束节点故障</text>

      <line class="l dash" x1="300" y1="446" x2="760" y2="446" marker-end="url(#mas-a)" />
      <text class="t3 c" x="530" y="440">提交后发公开事件 basicapp.workflow.approval-completed</text>
    </svg>
  </DiagramFrame>
</template>
