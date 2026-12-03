<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一次升级：先核对脚本目录与库，再抢台账上的升级锁；按台账记的结构版本决定建全部表还是执行脚本、补表补列。平台库失败即整次失败，租户独立库失败只让那个租户暂不可用" :min-width="660">
    <svg viewBox="0 0 800 628" role="img" aria-label="表结构升级器的执行流程与各处失败的去向">
      <defs>
        <marker id="tuf-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="tuf-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- ① 发现脚本 -->
      <rect class="n" x="20" y="16" width="330" height="52" rx="8" />
      <text class="t bold" x="36" y="38">① 发现脚本</text>
      <text class="t2 mono" x="36" y="57">Schema/&lt;版本&gt;/&lt;库类型&gt;/*.sql</text>
      <rect class="n-danger" x="390" y="16" width="390" height="52" rx="8" />
      <text class="t" x="406" y="38">目录名不是版本、库类型写错、脚本散放</text>
      <text class="t2 mono" x="406" y="57">RUNTIME_VALIDATION_003</text>
      <line class="l" x1="350" y1="42" x2="388" y2="42" marker-end="url(#tuf-a)" />

      <!-- ② 准备库 -->
      <rect class="n" x="20" y="92" width="330" height="60" rx="8" />
      <text class="t bold" x="36" y="113">② 准备库</text>
      <text class="t2" x="36" y="131">CreateDatabase 打开时先建库</text>
      <text class="t2" x="36" y="146">SQL Server 核对快照读；建台账两张表</text>
      <rect class="n-danger" x="390" y="96" width="390" height="52" rx="8" />
      <text class="t" x="406" y="118">连不上、库不存在、快照读没打开</text>
      <text class="t2 mono" x="406" y="137">RUNTIME_UNAVAILABLE_001</text>
      <line class="l" x1="350" y1="122" x2="388" y2="122" marker-end="url(#tuf-a)" />
      <line class="l" x1="185" y1="68" x2="185" y2="90" marker-end="url(#tuf-a)" />

      <!-- ③ 抢锁 -->
      <rect class="n-soft" x="20" y="176" width="330" height="52" rx="8" />
      <text class="t bold" x="36" y="198">③ 抢升级锁</text>
      <text class="t2" x="36" y="217">台账行条件更新；在跑的节点进维护模式</text>
      <rect class="n-warn" x="390" y="176" width="390" height="52" rx="8" />
      <text class="t" x="406" y="198">锁在别的节点手里：每 5 秒再抢一次</text>
      <text class="t2 mono" x="406" y="217">等满 LockWaitMinutes → RUNTIME_UNAVAILABLE_002</text>
      <line class="l" x1="350" y1="202" x2="388" y2="202" marker-end="url(#tuf-a)" />
      <line class="l" x1="185" y1="152" x2="185" y2="174" marker-end="url(#tuf-a)" />

      <!-- ④ 判定 -->
      <path class="l" d="M185 228 V240 H400 V250" marker-end="url(#tuf-a)" />
      <rect class="n-soft" x="240" y="252" width="320" height="40" rx="8" />
      <text class="t bold c m" x="400" y="272">④ 台账记的结构版本？</text>

      <path class="l" d="M240 272 H145 V318" marker-end="url(#tuf-a)" />
      <line class="l" x1="400" y1="292" x2="400" y2="318" marker-end="url(#tuf-a)" />
      <path class="l-brand" d="M560 272 H655 V318" marker-end="url(#tuf-ab)" />

      <rect class="n-green" x="20" y="320" width="250" height="64" rx="8" />
      <text class="t bold" x="36" y="341">空：新库</text>
      <text class="t2" x="36" y="359">按实体建全部表（orm-sync）</text>
      <text class="t2" x="36" y="375">登记为当前结构版本，不跑脚本</text>

      <rect class="n-danger" x="290" y="320" width="220" height="64" rx="8" />
      <text class="t bold" x="306" y="341">比应用还新</text>
      <text class="t2 mono" x="306" y="359">RUNTIME_VALIDATION_004</text>
      <text class="t2" x="306" y="375">旧程序不能连新库</text>

      <rect class="n-brand" x="530" y="320" width="250" height="64" rx="8" />
      <text class="t bold" x="546" y="341">不比应用新：已有库</text>
      <text class="t2" x="546" y="359">按版本执行比台账新的脚本</text>
      <text class="t2" x="546" y="375">一个脚本一个事务，一版跑完推进台账</text>

      <!-- 脚本的成败 -->
      <path class="l" d="M550 384 V438 H512" marker-end="url(#tuf-a)" />
      <text class="t3" x="556" y="430">失败</text>
      <rect class="n-danger" x="290" y="412" width="220" height="52" rx="8" />
      <text class="t" x="306" y="434">停下，原因写进台账</text>
      <text class="t2 mono" x="306" y="453">RUNTIME_UNAVAILABLE_001</text>

      <line class="l-brand" x1="680" y1="384" x2="680" y2="410" marker-end="url(#tuf-ab)" />
      <text class="t3" x="686" y="402">成功</text>
      <rect class="n-soft" x="580" y="412" width="200" height="52" rx="8" />
      <text class="t" x="596" y="434">跑了脚本或应用版本变了</text>
      <text class="t2" x="596" y="453">→ orm-sync 补缺的表与列</text>

      <!-- ⑤ 租户独立库 -->
      <line class="l" x1="145" y1="384" x2="145" y2="490" marker-end="url(#tuf-a)" />
      <path class="l" d="M680 464 V476 H420 V490" marker-end="url(#tuf-a)" />
      <rect class="n-brand" x="20" y="492" width="490" height="60" rx="8" />
      <text class="t bold" x="36" y="514">⑤ 平台库完成：同一把锁里逐个升级已就绪的租户独立库</text>
      <text class="t2" x="36" y="536">各库自己的台账与锁：先跑 tenant/ 里的脚本，再补表补列</text>
      <rect class="n-warn" x="530" y="492" width="250" height="60" rx="8" />
      <text class="t" x="546" y="511">某个独立库失败：记下，升下一个</text>
      <text class="t2 mono" x="546" y="529">RUNTIME_UNAVAILABLE_007</text>
      <text class="t3" x="546" y="545">这个租户 503，别的照常</text>
      <line class="l" x1="510" y1="522" x2="528" y2="522" marker-end="url(#tuf-a)" />

      <!-- ⑥ 收尾 -->
      <line class="l" x1="265" y1="552" x2="265" y2="570" marker-end="url(#tuf-a)" />
      <rect class="n-gray" x="20" y="572" width="760" height="40" rx="8" />
      <text class="t c m" x="400" y="592">⑥ 释放升级锁，输出报告：from · to · applied · runId · failures</text>
    </svg>
  </DiagramFrame>
</template>
