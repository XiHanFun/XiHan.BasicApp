<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="虚拟机在硬件之上模拟出整台机器，每台各带一个操作系统内核；容器是宿主上被隔离、被限额的普通进程，共享宿主的内核，只打包应用与它的运行库" :min-width="610">
    <svg viewBox="0 0 760 300" role="img" aria-label="虚拟机与容器的分层对比">
      <!-- 虚拟机 -->
      <text class="t bold" x="20" y="28">虚拟机</text>
      <text class="t3" x="80" y="28">每台各带一个完整的操作系统</text>

      <rect class="zone" x="20" y="44" width="165" height="156" rx="8" />
      <rect class="n-brand" x="30" y="54" width="145" height="40" rx="6" />
      <text class="t2 c m" x="102" y="74">应用 A</text>
      <rect class="n" x="30" y="102" width="145" height="40" rx="6" />
      <text class="t2 c m" x="102" y="122">运行库</text>
      <rect class="n-warn" x="30" y="150" width="145" height="40" rx="6" />
      <text class="t2 c m" x="102" y="170">客户机操作系统与内核</text>

      <rect class="zone" x="195" y="44" width="165" height="156" rx="8" />
      <rect class="n-brand" x="205" y="54" width="145" height="40" rx="6" />
      <text class="t2 c m" x="277" y="74">应用 B</text>
      <rect class="n" x="205" y="102" width="145" height="40" rx="6" />
      <text class="t2 c m" x="277" y="122">运行库</text>
      <rect class="n-warn" x="205" y="150" width="145" height="40" rx="6" />
      <text class="t2 c m" x="277" y="170">客户机操作系统与内核</text>

      <rect class="n-soft" x="20" y="208" width="340" height="36" rx="6" />
      <text class="t2 c m" x="190" y="226">虚拟机监控程序（Hypervisor）</text>
      <rect class="n-gray" x="20" y="252" width="340" height="36" rx="6" />
      <text class="t2 c m" x="190" y="270">硬件</text>

      <!-- 容器 -->
      <text class="t bold" x="400" y="28">容器</text>
      <text class="t3" x="446" y="28">共享宿主内核，只打包应用与运行库</text>

      <rect class="zone" x="400" y="44" width="110" height="108" rx="8" />
      <rect class="n-brand" x="408" y="54" width="94" height="40" rx="6" />
      <text class="t2 c m" x="455" y="74">应用 A</text>
      <rect class="n" x="408" y="102" width="94" height="40" rx="6" />
      <text class="t2 c m" x="455" y="122">运行库</text>

      <rect class="zone" x="520" y="44" width="110" height="108" rx="8" />
      <rect class="n-brand" x="528" y="54" width="94" height="40" rx="6" />
      <text class="t2 c m" x="575" y="74">应用 B</text>
      <rect class="n" x="528" y="102" width="94" height="40" rx="6" />
      <text class="t2 c m" x="575" y="122">运行库</text>

      <rect class="zone" x="640" y="44" width="110" height="108" rx="8" />
      <rect class="n-brand" x="648" y="54" width="94" height="40" rx="6" />
      <text class="t2 c m" x="695" y="74">应用 C</text>
      <rect class="n" x="648" y="102" width="94" height="40" rx="6" />
      <text class="t2 c m" x="695" y="122">运行库</text>

      <rect class="n-warn" x="400" y="160" width="350" height="40" rx="6" />
      <text class="t2 c" x="575" y="177">容器运行时</text>
      <text class="t3 c" x="575" y="193">命名空间隔离视图，cgroup 限制 CPU 与内存</text>
      <rect class="n-soft" x="400" y="208" width="350" height="36" rx="6" />
      <text class="t2 c m" x="575" y="226">宿主操作系统（一个内核）</text>
      <rect class="n-gray" x="400" y="252" width="350" height="36" rx="6" />
      <text class="t2 c m" x="575" y="270">硬件或虚拟机</text>
    </svg>
  </DiagramFrame>
</template>
