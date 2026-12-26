<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="定义按名字多版本，只有已发布的版本能发起；实例执行一波节点后停在等待点（书签），被办理、到期或信号唤醒后继续，直到完成、故障、取消或终止" :width="780" :min-width="640">
    <svg viewBox="0 0 780 400" role="img" aria-label="流程定义与实例的生命周期">
      <defs>
        <marker id="mwl-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mwl-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mwl-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mwl-ad" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-danger" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 流程定义 -->
      <rect class="zone" x="16" y="16" width="748" height="144" rx="10" />
      <text class="t2" x="30" y="36">流程定义（同名多版本，WorkflowJson）</text>
      <rect class="n" x="36" y="50" width="140" height="56" rx="8" />
      <text class="t bold c" x="106" y="73">草稿 Draft</text>
      <text class="t3 c" x="106" y="93">可改、可删、可发布</text>
      <rect class="n-brand" x="286" y="50" width="160" height="56" rx="8" />
      <text class="t bold c" x="366" y="73">已发布 Published</text>
      <text class="t3 c" x="366" y="93">可发起实例</text>
      <rect class="n-gray" x="520" y="50" width="124" height="56" rx="8" />
      <text class="t bold c" x="582" y="73">已停用</text>
      <text class="t3 c" x="582" y="93">不再发起，存量跑完</text>
      <rect class="n-gray" x="664" y="50" width="88" height="56" rx="8" />
      <text class="t bold c" x="708" y="73">已归档</text>
      <text class="t3 c" x="708" y="93">任意状态可归档</text>

      <line class="l-brand" x1="176" y1="78" x2="284" y2="78" marker-end="url(#mwl-ab)" />
      <text class="t3 c mono" x="230" y="70">publish</text>
      <text class="t3 c" x="230" y="96">业务 + 结构校验</text>
      <line class="l" x1="446" y1="78" x2="518" y2="78" marker-end="url(#mwl-a)" />
      <text class="t3 c mono" x="482" y="70">disable</text>
      <path class="l dash" d="M330 106 V128 H106 V108" marker-end="url(#mwl-a)" />
      <text class="t3 c" x="218" y="148">new-version：以最新版本为底复制出新草稿，版本加一</text>

      <!-- 发起 -->
      <path class="l-brand" d="M410 106 V190 H120 V208" marker-end="url(#mwl-ab)" />
      <text class="t3 mono" x="418" y="184">start</text>

      <!-- 流程实例 -->
      <rect class="zone" x="16" y="172" width="748" height="216" rx="10" />
      <text class="t2" x="610" y="192">流程实例（按分区存放）</text>
      <rect class="n" x="40" y="210" width="160" height="64" rx="8" />
      <text class="t bold c" x="120" y="236">发起</text>
      <text class="t3 c" x="120" y="257">取已发布版本，带变量</text>
      <rect class="n-brand" x="300" y="210" width="180" height="64" rx="8" />
      <text class="t bold c" x="390" y="236">运行中 Running</text>
      <text class="t3 c" x="390" y="257">执行一波节点，遇等待点停下</text>
      <rect class="n-soft" x="300" y="310" width="180" height="60" rx="8" />
      <text class="t c" x="390" y="334">等待点（书签）</text>
      <text class="t3 c" x="390" y="354">用户任务、定时、信号、子流程</text>
      <rect class="n-warn" x="40" y="310" width="160" height="60" rx="8" />
      <text class="t bold c" x="120" y="334">已挂起</text>
      <text class="t3 c" x="120" y="354">书签保留，到期不恢复</text>
      <rect class="n-green" x="560" y="204" width="190" height="56" rx="8" />
      <text class="t bold c" x="655" y="226">已完成 Completed</text>
      <text class="t3 c" x="655" y="246">带结论的结束节点回写业务</text>
      <rect class="n-danger" x="560" y="270" width="190" height="48" rx="8" />
      <text class="t bold c" x="655" y="290">已故障 Faulted</text>
      <text class="t3 c" x="655" y="308">retry 后从故障节点继续</text>
      <rect class="n-gray" x="560" y="328" width="190" height="48" rx="8" />
      <text class="t bold c" x="655" y="348">已取消 · 已终止</text>
      <text class="t3 c" x="655" y="366">取消可按定义逆序补偿</text>

      <line class="l-brand" x1="200" y1="242" x2="298" y2="242" marker-end="url(#mwl-ab)" />
      <line class="l" x1="370" y1="274" x2="370" y2="308" marker-end="url(#mwl-a)" />
      <text class="t3 e" x="364" y="296">等待</text>
      <line class="l-green" x1="410" y1="310" x2="410" y2="276" marker-end="url(#mwl-ag)" />
      <text class="t3" x="416" y="296">办理、到期、信号</text>
      <path class="l dash" d="M300 266 L202 318" marker-end="url(#mwl-a)" marker-start="url(#mwl-a)" />
      <text class="t3 mono" x="148" y="292">suspend</text>
      <text class="t3 mono" x="148" y="305">resume</text>
      <line class="l-green" x1="480" y1="232" x2="558" y2="232" marker-end="url(#mwl-ag)" />
      <line class="l-danger" x1="480" y1="254" x2="558" y2="290" marker-end="url(#mwl-ad)" />
      <path class="l dash" d="M480 266 L558 348" marker-end="url(#mwl-a)" />
    </svg>
  </DiagramFrame>
</template>
