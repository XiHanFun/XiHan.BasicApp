<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="接入 Nacos 后：每个实例启动时按命名空间、分组与 Data ID 取一份文档，运行中轮询变化（2.x 长轮询，3.x 每 30 秒取一次比较）；连接串、密钥与 Nacos 账号仍由环境变量或 Service Binding 提供" :width="760" :min-width="620">
    <svg viewBox="0 0 760 380" role="img" aria-label="Nacos 接入拓扑">
      <defs>
        <marker id="dnt-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dnt-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 发布者 -->
      <rect class="n" x="16" y="124" width="128" height="64" rx="8" />
      <text class="t bold c" x="80" y="150">运维人员</text>
      <text class="t3 c" x="80" y="170">控制台 / Open API</text>
      <line class="l-brand" x1="144" y1="156" x2="182" y2="156" marker-end="url(#dnt-ab)" />

      <!-- Nacos -->
      <rect class="zone" x="168" y="16" width="258" height="284" rx="10" />
      <text class="t2" x="182" y="36">Nacos 2.x、3.x · 8848 端口 · /nacos</text>

      <rect class="n-brand" x="184" y="48" width="226" height="188" rx="8" />
      <text class="t bold" x="198" y="70">命名空间 basicapp-prod</text>
      <rect class="n" x="198" y="84" width="198" height="138" rx="6" />
      <text class="t2" x="210" y="104">分组 XIHAN_BASICAPP</text>
      <rect class="n-soft" x="212" y="118" width="170" height="88" rx="6" />
      <text class="t3 c" x="297" y="140">Data ID</text>
      <text class="t2 c mono" x="297" y="162">xihan-basicapp.json</text>
      <text class="t3 c" x="297" y="184">JSON，结构同 appsettings</text>

      <rect class="n-gray dash" x="184" y="248" width="108" height="40" rx="6" />
      <text class="t2 c mono" x="238" y="272">basicapp-dev</text>
      <rect class="n-gray dash" x="302" y="248" width="108" height="40" rx="6" />
      <text class="t2 c mono" x="356" y="272">basicapp-test</text>

      <!-- BasicApp 实例 -->
      <rect class="zone" x="520" y="16" width="224" height="284" rx="10" />
      <text class="t2" x="534" y="36">BasicApp 实例</text>

      <rect class="n" x="540" y="60" width="188" height="56" rx="8" />
      <text class="t bold c" x="634" y="84">实例 1</text>
      <text class="t3 c" x="634" y="104">启动读一次，运行中轮询变化</text>

      <rect class="n" x="540" y="128" width="188" height="56" rx="8" />
      <text class="t bold c" x="634" y="152">实例 2</text>
      <text class="t3 c" x="634" y="172">启动读一次，运行中轮询变化</text>

      <rect class="n dash" x="540" y="196" width="188" height="56" rx="8" />
      <text class="t bold c" x="634" y="220">实例 N</text>
      <text class="t3 c" x="634" y="240">同一份配置，各自监听</text>

      <!-- 读取与监听 -->
      <text class="t3 c" x="475" y="78">读取与监听</text>
      <line class="l-brand" x1="538" y1="88" x2="412" y2="88" marker-start="url(#dnt-ab)" marker-end="url(#dnt-ab)" />
      <line class="l-brand" x1="538" y1="156" x2="412" y2="156" marker-start="url(#dnt-ab)" marker-end="url(#dnt-ab)" />
      <line class="l-brand" x1="538" y1="224" x2="412" y2="224" marker-start="url(#dnt-ab)" marker-end="url(#dnt-ab)" />

      <!-- 接口说明 -->
      <rect class="n-soft" x="16" y="316" width="410" height="52" rx="8" />
      <text class="t3" x="28" y="337">2.x：读取 GET /v1/cs/configs，长轮询 /v1/cs/configs/listener</text>
      <text class="t3" x="28" y="356">3.x：读取 GET /v3/client/cs/config，每 30 秒取一次比较</text>

      <!-- 密钥与连接 -->
      <rect class="n-warn" x="520" y="316" width="224" height="52" rx="8" />
      <text class="t2 bold c" x="632" y="337">环境变量 · Service Binding</text>
      <text class="t3 c" x="632" y="356">连接串、密钥、Nacos 地址与账号</text>
      <line class="l dash" x1="632" y1="316" x2="632" y2="302" marker-end="url(#dnt-a)" />
    </svg>
  </DiagramFrame>
</template>
