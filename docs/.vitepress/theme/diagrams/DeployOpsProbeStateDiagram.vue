<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="应用聚合状态与三个探针的结果：有健康项降级时 Ready 被压成 Degraded，就绪探针照样 200；停止时先进 Draining，就绪探针转 503、存活探针仍 200" :min-width="690">
    <svg viewBox="0 0 864 236" role="img" aria-label="应用状态与探针">
      <defs>
        <marker id="dops-psd-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="dops-psd-aw" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-warn" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 上方的推进方向 -->
      <text class="t3 c" x="334" y="18">启动依次推进</text>
      <line class="l" x1="140" y1="28" x2="528" y2="28" marker-end="url(#dops-psd-a)" />
      <text class="t3 c" x="574" y="18">降级 ⇄ 恢复</text>
      <line class="l-warn" x1="500" y1="36" x2="566" y2="36" marker-start="url(#dops-psd-aw)" marker-end="url(#dops-psd-aw)" />
      <text class="t3 c" x="694" y="18">停止</text>
      <line class="l" x1="620" y1="28" x2="768" y2="28" marker-end="url(#dops-psd-a)" />

      <!-- 状态行 -->
      <text class="t bold" x="12" y="72">聚合状态</text>

      <rect class="n" x="138" y="44" width="72" height="48" rx="6" />
      <text class="t2 bold c" x="174" y="64">Declared</text>
      <text class="t3 c" x="174" y="82">已声明</text>

      <rect class="n" x="218" y="44" width="72" height="48" rx="6" />
      <text class="t2 bold c" x="254" y="64">Resolved</text>
      <text class="t3 c" x="254" y="82">已解析</text>

      <rect class="n" x="298" y="44" width="72" height="48" rx="6" />
      <text class="t2 bold c" x="334" y="64">Configured</text>
      <text class="t3 c" x="334" y="82">已注册服务</text>

      <rect class="n" x="378" y="44" width="72" height="48" rx="6" />
      <text class="t2 bold c" x="414" y="64">Started</text>
      <text class="t3 c" x="414" y="82">已启动</text>

      <rect class="n-green" x="458" y="44" width="72" height="48" rx="6" />
      <text class="t2 bold c" x="494" y="64">Ready</text>
      <text class="t3 c" x="494" y="82">就绪</text>

      <rect class="n-warn" x="538" y="44" width="72" height="48" rx="6" />
      <text class="t2 bold c" x="574" y="64">Degraded</text>
      <text class="t3 c" x="574" y="82">降级</text>

      <rect class="n-gray" x="618" y="44" width="72" height="48" rx="6" />
      <text class="t2 bold c" x="654" y="64">Draining</text>
      <text class="t3 c" x="654" y="82">排空</text>

      <rect class="n-gray" x="698" y="44" width="72" height="48" rx="6" />
      <text class="t2 bold c" x="734" y="64">Stopped</text>
      <text class="t3 c" x="734" y="82">已停止</text>

      <rect class="n-danger" x="778" y="44" width="72" height="48" rx="6" />
      <text class="t2 bold c" x="814" y="64">Failed</text>
      <text class="t3 c" x="814" y="82">失败</text>

      <!-- 探针行：startup -->
      <text class="t2 mono" x="12" y="127">/health/startup</text>
      <rect class="n-soft" x="138" y="110" width="72" height="26" rx="4" />
      <text class="t3 c m" x="174" y="123">503</text>
      <rect class="n-soft" x="218" y="110" width="72" height="26" rx="4" />
      <text class="t3 c m" x="254" y="123">503</text>
      <rect class="n-soft" x="298" y="110" width="72" height="26" rx="4" />
      <text class="t3 c m" x="334" y="123">503</text>
      <rect class="n-green" x="378" y="110" width="72" height="26" rx="4" />
      <text class="t3 c m" x="414" y="123">200</text>
      <rect class="n-green" x="458" y="110" width="72" height="26" rx="4" />
      <text class="t3 c m" x="494" y="123">200</text>
      <rect class="n-green" x="538" y="110" width="72" height="26" rx="4" />
      <text class="t3 c m" x="574" y="123">200</text>
      <rect class="n-green" x="618" y="110" width="72" height="26" rx="4" />
      <text class="t3 c m" x="654" y="123">200</text>
      <rect class="n-green" x="698" y="110" width="72" height="26" rx="4" />
      <text class="t3 c m" x="734" y="123">200</text>
      <rect class="n-soft" x="778" y="110" width="72" height="26" rx="4" />
      <text class="t3 c m" x="814" y="123">中止启动</text>

      <!-- 探针行：ready -->
      <text class="t2 mono" x="12" y="163">/health/ready</text>
      <rect class="n-soft" x="138" y="146" width="72" height="26" rx="4" />
      <text class="t3 c m" x="174" y="159">503</text>
      <rect class="n-soft" x="218" y="146" width="72" height="26" rx="4" />
      <text class="t3 c m" x="254" y="159">503</text>
      <rect class="n-soft" x="298" y="146" width="72" height="26" rx="4" />
      <text class="t3 c m" x="334" y="159">503</text>
      <rect class="n-soft" x="378" y="146" width="72" height="26" rx="4" />
      <text class="t3 c m" x="414" y="159">503</text>
      <rect class="n-green" x="458" y="146" width="72" height="26" rx="4" />
      <text class="t3 c m" x="494" y="159">200</text>
      <rect class="n-green" x="538" y="146" width="72" height="26" rx="4" />
      <text class="t3 c m" x="574" y="159">200</text>
      <rect class="n-soft" x="618" y="146" width="72" height="26" rx="4" />
      <text class="t3 c m" x="654" y="159">503</text>
      <rect class="n-soft" x="698" y="146" width="72" height="26" rx="4" />
      <text class="t3 c m" x="734" y="159">503</text>
      <rect class="n-soft" x="778" y="146" width="72" height="26" rx="4" />
      <text class="t3 c m" x="814" y="159">503</text>

      <!-- 探针行：live -->
      <text class="t2 mono" x="12" y="199">/health/live</text>
      <rect class="n-green" x="138" y="182" width="72" height="26" rx="4" />
      <text class="t3 c m" x="174" y="195">200</text>
      <rect class="n-green" x="218" y="182" width="72" height="26" rx="4" />
      <text class="t3 c m" x="254" y="195">200</text>
      <rect class="n-green" x="298" y="182" width="72" height="26" rx="4" />
      <text class="t3 c m" x="334" y="195">200</text>
      <rect class="n-green" x="378" y="182" width="72" height="26" rx="4" />
      <text class="t3 c m" x="414" y="195">200</text>
      <rect class="n-green" x="458" y="182" width="72" height="26" rx="4" />
      <text class="t3 c m" x="494" y="195">200</text>
      <rect class="n-green" x="538" y="182" width="72" height="26" rx="4" />
      <text class="t3 c m" x="574" y="195">200</text>
      <rect class="n-green" x="618" y="182" width="72" height="26" rx="4" />
      <text class="t3 c m" x="654" y="195">200</text>
      <rect class="n-green" x="698" y="182" width="72" height="26" rx="4" />
      <text class="t3 c m" x="734" y="195">200</text>
      <rect class="n-soft" x="778" y="182" width="72" height="26" rx="4" />
      <text class="t3 c m" x="814" y="195">503</text>

      <!-- 监听时机 -->
      <rect class="zone" x="138" y="216" width="312" height="16" rx="4" />
      <text class="t3 c m" x="294" y="224">宿主在这几个阶段还没开始监听，外面连不上端口</text>
    </svg>
  </DiagramFrame>
</template>
