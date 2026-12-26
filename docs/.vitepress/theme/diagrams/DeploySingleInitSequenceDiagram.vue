<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="首次初始化的顺序：先建空库，再用命令模式执行 schema upgrade 与 seed（都不监听端口，成功即退出码 0），最后启动服务；启动时的自动升级看到台账已是最新就直接跳过" :width="760" :min-width="608">
    <svg viewBox="0 0 760 500" role="img" aria-label="首次初始化时序">
      <defs>
        <marker id="dsis-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dsis-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dsis-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 参与方 -->
      <rect class="n" x="40" y="12" width="120" height="48" rx="8" />
      <text class="t bold c" x="100" y="41">运维</text>

      <rect class="n-brand" x="216" y="12" width="148" height="48" rx="8" />
      <text class="t bold c" x="290" y="33">命令模式</text>
      <text class="t3 c" x="290" y="51">不监听端口</text>

      <rect class="n" x="416" y="12" width="128" height="48" rx="8" />
      <text class="t bold c" x="480" y="41">关系库</text>

      <rect class="n-brand" x="596" y="12" width="148" height="48" rx="8" />
      <text class="t bold c" x="670" y="33">宿主进程</text>
      <text class="t3 c" x="670" y="51">服务模式</text>

      <!-- 生命线 -->
      <line class="l dash" x1="100" y1="60" x2="100" y2="486" />
      <line class="l dash" x1="290" y1="60" x2="290" y2="486" />
      <line class="l dash" x1="480" y1="60" x2="480" y2="486" />
      <line class="l dash" x1="670" y1="60" x2="670" y2="486" />

      <!-- 建库 -->
      <text class="t3" x="110" y="88">建空库（或打开 CreateDatabase）</text>
      <line class="l" x1="100" y1="96" x2="478" y2="96" marker-end="url(#dsis-a)" />

      <!-- schema upgrade -->
      <text class="t2 mono" x="110" y="128">schema upgrade</text>
      <line class="l-brand" x1="100" y1="136" x2="288" y2="136" marker-end="url(#dsis-ab)" />
      <text class="t3" x="300" y="160">建台账两张表，抢升级锁</text>
      <line class="l" x1="290" y1="168" x2="478" y2="168" marker-end="url(#dsis-a)" />
      <text class="t3" x="300" y="192">按实体建表，或执行脚本再补表补列</text>
      <line class="l" x1="290" y1="200" x2="478" y2="200" marker-end="url(#dsis-a)" />
      <text class="t3" x="300" y="224">登记结构版本，释放锁</text>
      <line class="l" x1="290" y1="232" x2="478" y2="232" marker-end="url(#dsis-a)" />
      <text class="t3" x="110" y="256">JSON 报告，退出码 0</text>
      <line class="l-green dash" x1="290" y1="264" x2="102" y2="264" marker-end="url(#dsis-ag)" />

      <!-- seed -->
      <text class="t2 mono" x="110" y="296">seed</text>
      <line class="l-brand" x1="100" y1="304" x2="288" y2="304" marker-end="url(#dsis-ab)" />
      <text class="t3" x="300" y="328">按号段写种子（superadmin 等）</text>
      <line class="l" x1="290" y1="336" x2="478" y2="336" marker-end="url(#dsis-a)" />
      <text class="t3" x="110" y="360">completed，退出码 0</text>
      <line class="l-green dash" x1="290" y1="368" x2="102" y2="368" marker-end="url(#dsis-ag)" />

      <!-- 启动 -->
      <text class="t2" x="110" y="400">启动服务</text>
      <line class="l-brand" x1="100" y1="408" x2="668" y2="408" marker-end="url(#dsis-ab)" />
      <text class="t3" x="490" y="432">AutoUpgrade：台账已是最新，跳过</text>
      <line class="l dash" x1="670" y1="440" x2="482" y2="440" marker-end="url(#dsis-a)" />

      <rect class="n-green" x="560" y="452" width="184" height="40" rx="8" />
      <text class="t2 c" x="652" y="469">开始监听 9710</text>
      <text class="t3 c" x="652" y="485">superadmin 登录后立即改密码</text>
    </svg>
  </DiagramFrame>
</template>
