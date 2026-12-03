<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="多实例共用一个库调度：每个节点按周期写心跳、抢占到期的触发器并在本节点运行；持有领导租约的节点另外负责失联恢复与历史清理，租约过期由别的节点接手" :min-width="720">
    <svg viewBox="0 0 900 372" role="img" aria-label="作业调度的选主与抢占">
      <defs>
        <marker id="pjl-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pjl-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 节点 A：领导者 -->
      <rect class="n-brand" x="20" y="16" width="270" height="140" rx="8" />
      <text class="t bold c" x="155" y="40">节点 A（持有领导租约）</text>
      <text class="t2" x="40" y="66">每个轮询周期（缺省 1 秒）：</text>
      <text class="t2" x="40" y="88">写心跳</text>
      <text class="t2" x="40" y="108">续领导租约</text>
      <text class="t2 tb bold" x="40" y="128">维护：恢复失联节点的运行、清历史</text>
      <text class="t2" x="40" y="148">抢占到期触发器，在本节点运行</text>

      <!-- 节点 B -->
      <rect class="n" x="315" y="16" width="270" height="140" rx="8" />
      <text class="t bold c" x="450" y="40">节点 B</text>
      <text class="t2" x="335" y="66">每个轮询周期：</text>
      <text class="t2" x="335" y="88">写心跳</text>
      <text class="t2" x="335" y="108">争取领导租约（已被持有）</text>
      <text class="t2" x="335" y="128">抢占到期触发器，在本节点运行</text>

      <!-- 节点 C -->
      <rect class="n" x="610" y="16" width="270" height="140" rx="8" />
      <text class="t bold c" x="745" y="40">节点 C</text>
      <text class="t2" x="630" y="66">每个轮询周期：</text>
      <text class="t2" x="630" y="88">写心跳</text>
      <text class="t2" x="630" y="108">争取领导租约（已被持有）</text>
      <text class="t2" x="630" y="128">抢占到期触发器，在本节点运行</text>

      <!-- 连线 -->
      <line class="l-brand" x1="155" y1="156" x2="155" y2="222" marker-end="url(#pjl-ab)" />
      <line class="l" x1="450" y1="156" x2="450" y2="222" marker-end="url(#pjl-a)" />
      <line class="l" x1="745" y1="156" x2="745" y2="222" marker-end="url(#pjl-a)" />
      <text class="t3" x="163" y="194">租约过期由别的节点接手</text>
      <text class="t3" x="458" y="194">一条触发器只给一个节点</text>
      <text class="t3" x="753" y="194">心跳超时即算失联</text>

      <!-- 平台库 -->
      <rect class="zone" x="10" y="226" width="880" height="136" rx="10" />
      <text class="t2" x="24" y="246">平台库里的五张框架表（Scheduling.Database）</text>

      <rect class="n-brand" x="20" y="258" width="164" height="56" rx="6" />
      <text class="t2 c mono" x="102" y="281">scheduler_lease_entity</text>
      <text class="t3 c" x="102" y="301">领导租约</text>

      <rect class="n" x="194" y="258" width="164" height="56" rx="6" />
      <text class="t2 c mono" x="276" y="281">scheduler_node_entity</text>
      <text class="t3 c" x="276" y="301">节点与心跳</text>

      <rect class="n" x="368" y="258" width="164" height="56" rx="6" />
      <text class="t2 c mono" x="450" y="281">trigger_entity</text>
      <text class="t3 c" x="450" y="301">触发器，抢到即标上节点</text>

      <rect class="n" x="542" y="258" width="164" height="56" rx="6" />
      <text class="t2 c mono" x="624" y="281">job_entity</text>
      <text class="t3 c" x="624" y="301">作业定义</text>

      <rect class="n" x="716" y="258" width="164" height="56" rx="6" />
      <text class="t2 c mono" x="798" y="281">job_run_entity</text>
      <text class="t3 c" x="798" y="301">运行历史</text>

      <text class="t3" x="24" y="344">AllowConcurrent 为假（缺省）时，整个集群同一时刻最多一次运行；下一次按计划的触发被阻塞到上一次结束</text>
    </svg>
  </DiagramFrame>
</template>
