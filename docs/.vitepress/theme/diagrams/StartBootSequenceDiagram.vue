<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="Development 配置下一次 dotnet run 依次建库建表、开始监听、执行种子；前端开发服务器把接口路径代理到后端，种子完成后即可登录" :min-width="600">
    <svg viewBox="0 0 740 312" role="img" aria-label="本机启动顺序">
      <defs>
        <marker id="sbs-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="sbs-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="sbs-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 后端泳道 -->
      <rect class="zone" x="8" y="12" width="724" height="104" rx="10" />
      <text class="t bold" x="22" y="62">后端</text>
      <text class="t3 mono" x="22" y="80">dotnet run</text>

      <rect class="n" x="108" y="32" width="110" height="68" rx="8" />
      <text class="t bold c" x="163" y="56">装配宿主</text>
      <text class="t2 c" x="163" y="74">读配置与绑定</text>
      <text class="t3 c" x="163" y="90">缺库连接即中断</text>

      <rect class="n" x="234" y="32" width="110" height="68" rx="8" />
      <text class="t bold c" x="289" y="56">表结构升级</text>
      <text class="t2 c" x="289" y="74">建库、建表补列</text>
      <text class="t3 c" x="289" y="90">写版本台账</text>

      <rect class="n-brand" x="360" y="32" width="110" height="68" rx="8" />
      <text class="t bold c" x="415" y="56">开始监听</text>
      <text class="t2 c mono" x="415" y="74">:9710 / :9711</text>
      <text class="t3 c" x="415" y="90">开发配置按实体补表</text>

      <rect class="n" x="486" y="32" width="110" height="68" rx="8" />
      <text class="t bold c" x="541" y="56">执行种子</text>
      <text class="t2 c mono" x="541" y="74">RunOnStartup</text>
      <text class="t3 c" x="541" y="90">账号、菜单、演示</text>

      <rect class="n-green" x="612" y="32" width="110" height="68" rx="8" />
      <text class="t bold c" x="667" y="56">就绪</text>
      <text class="t2 c" x="667" y="74">种子跑完</text>
      <text class="t3 c" x="667" y="90">此后可以登录</text>

      <line class="l" x1="218" y1="66" x2="232" y2="66" marker-end="url(#sbs-a)" />
      <line class="l" x1="344" y1="66" x2="358" y2="66" marker-end="url(#sbs-a)" />
      <line class="l" x1="470" y1="66" x2="484" y2="66" marker-end="url(#sbs-a)" />
      <line class="l" x1="596" y1="66" x2="610" y2="66" marker-end="url(#sbs-a)" />

      <!-- 前端泳道 -->
      <rect class="zone" x="8" y="140" width="724" height="72" rx="10" />
      <text class="t bold" x="22" y="172">前端</text>
      <text class="t3 mono" x="22" y="190">frontend/</text>

      <rect class="n" x="108" y="154" width="110" height="44" rx="8" />
      <text class="t c mono" x="163" y="172">pnpm install</text>
      <text class="t3 c" x="163" y="188">装依赖</text>

      <rect class="n-brand" x="234" y="154" width="110" height="44" rx="8" />
      <text class="t c mono" x="289" y="172">pnpm dev</text>
      <text class="t3 c mono" x="289" y="188">:9100</text>

      <line class="l" x1="218" y1="176" x2="232" y2="176" marker-end="url(#sbs-a)" />

      <!-- 开发服务器代理到后端 -->
      <path class="l-brand" d="M289 154 V128 H415 V102" marker-end="url(#sbs-ab)" />
      <text class="t3" x="424" y="132">/api、/hubs、/blobs 等代理到后端</text>

      <!-- 浏览器泳道 -->
      <rect class="zone" x="8" y="236" width="724" height="64" rx="10" />
      <text class="t bold" x="22" y="272">浏览器</text>

      <rect class="n-soft" x="360" y="248" width="362" height="40" rx="8" />
      <text class="t c mono" x="541" y="264">http://localhost:9100</text>
      <text class="t2 c" x="541" y="280">租户留空，以 superadmin 登录</text>

      <path class="l" d="M380 248 V224 H289 V200" marker-end="url(#sbs-a)" />
      <line class="l-green dash" x1="667" y1="100" x2="667" y2="246" marker-end="url(#sbs-ag)" />
      <text class="t3 e" x="660" y="228">种子完成后登录</text>
    </svg>
  </DiagramFrame>
</template>
