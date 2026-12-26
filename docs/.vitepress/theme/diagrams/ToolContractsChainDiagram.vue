<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="后端是契约真源：contracts export 把操作、Hub 与公开事件写成三份入库的 JSON，gen:contracts 再由前两份生成前端契约层；本地 pnpm check 与 CI 都重新生成并比对，有差异即失败" :width="800" :min-width="660">
    <svg viewBox="0 0 800 448" role="img" aria-label="从后端导出契约到前端生成契约层，以及两道漂移门禁">
      <defs>
        <marker id="tcc-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="tcc-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 后端 -->
      <rect class="zone" x="20" y="16" width="200" height="228" rx="10" />
      <text class="t2 bold" x="32" y="34">后端：契约真源</text>
      <rect class="n-brand" x="32" y="46" width="176" height="56" rx="8" />
      <text class="t bold" x="44" y="68">操作</text>
      <text class="t3" x="44" y="88">请求、响应、权限码、Expose</text>
      <rect class="n" x="32" y="114" width="176" height="56" rx="8" />
      <text class="t bold" x="44" y="136">Hub 登记</text>
      <text class="t3" x="44" y="156">推送方法、客户端可调方法</text>
      <rect class="n" x="32" y="182" width="176" height="50" rx="8" />
      <text class="t bold" x="44" y="203">公开事件</text>
      <text class="t3" x="44" y="221">主题与载荷类型</text>

      <!-- contracts export -->
      <text class="t3 mono c" x="260" y="34">contracts</text>
      <text class="t3 mono c" x="260" y="48">export</text>
      <line class="l-brand" x1="208" y1="74" x2="310" y2="74" marker-end="url(#tcc-ab)" />
      <line class="l" x1="208" y1="142" x2="310" y2="142" marker-end="url(#tcc-a)" />
      <line class="l" x1="208" y1="207" x2="310" y2="207" marker-end="url(#tcc-a)" />

      <!-- 导出的三个文件 -->
      <rect class="zone" x="300" y="16" width="200" height="228" rx="10" />
      <text class="t2 bold mono" x="312" y="34">frontend/contracts/</text>
      <rect class="n-soft" x="312" y="46" width="176" height="56" rx="8" />
      <text class="t bold mono" x="324" y="68">openapi.json</text>
      <text class="t3" x="324" y="88">OpenAPI 3.1 + x-xihan-*</text>
      <rect class="n-soft" x="312" y="114" width="176" height="56" rx="8" />
      <text class="t bold mono" x="324" y="136">realtime.json</text>
      <text class="t3" x="324" y="156">Hub 路径与方法名</text>
      <rect class="n-soft" x="312" y="182" width="176" height="50" rx="8" />
      <text class="t bold mono" x="324" y="203">events.json</text>
      <text class="t3" x="324" y="221">事件载荷的 JSON Schema</text>

      <!-- gen:contracts -->
      <text class="t3 mono c" x="545" y="34">pnpm</text>
      <text class="t3 mono c" x="545" y="48">gen:contracts</text>
      <path class="l-brand" d="M488 74 H530 V64 H600" marker-end="url(#tcc-ab)" />
      <path class="l" d="M488 142 H540 V240 H600" marker-end="url(#tcc-a)" />

      <!-- 生成的五个文件 -->
      <rect class="zone" x="590" y="16" width="190" height="256" rx="10" />
      <text class="t2 bold mono" x="602" y="34">packages/contracts/</text>
      <rect class="n" x="602" y="46" width="166" height="36" rx="6" />
      <text class="t2 mono m" x="612" y="64">types.ts</text>
      <text class="t3 m" x="700" y="64">类型</text>
      <rect class="n" x="602" y="90" width="166" height="36" rx="6" />
      <text class="t2 mono m" x="612" y="108">operations.ts</text>
      <text class="t3 m" x="700" y="108">调用函数</text>
      <rect class="n" x="602" y="134" width="166" height="36" rx="6" />
      <text class="t2 mono m" x="612" y="152">permissions.ts</text>
      <text class="t3 m" x="700" y="152">权限码</text>
      <rect class="n" x="602" y="178" width="166" height="36" rx="6" />
      <text class="t2 mono m" x="612" y="196">enums.ts</text>
      <text class="t3 m" x="700" y="196">字符串枚举</text>
      <rect class="n" x="602" y="222" width="166" height="36" rx="6" />
      <text class="t2 mono m" x="612" y="240">realtime.ts</text>
      <text class="t3 m" x="700" y="240">推送方法名</text>

      <!-- 去向 -->
      <line class="l" x1="400" y1="232" x2="400" y2="290" marker-end="url(#tcc-a)" />
      <rect class="n-gray" x="300" y="292" width="200" height="44" rx="8" />
      <text class="t c m" x="400" y="314">插件按它订阅公开事件</text>

      <line class="l-brand" x1="685" y1="272" x2="685" y2="290" marker-end="url(#tcc-ab)" />
      <rect class="n-green" x="590" y="292" width="190" height="44" rx="8" />
      <text class="t2 bold" x="602" y="310">页面与模块</text>
      <text class="t3 mono" x="602" y="327">import … from '~/contracts'</text>

      <!-- 门禁 -->
      <rect class="zone" x="20" y="356" width="760" height="80" rx="10" />
      <text class="t2 bold" x="32" y="374">门禁：重新生成的内容与入库的不同即失败</text>
      <rect class="n-warn" x="32" y="384" width="440" height="42" rx="8" />
      <text class="t2 bold" x="44" y="401">CI「契约漂移门禁」</text>
      <text class="t3 mono" x="44" y="418">contracts export → git diff --exit-code → contracts:check</text>
      <rect class="n-soft" x="488" y="384" width="280" height="42" rx="8" />
      <text class="t2 bold mono" x="500" y="401">pnpm check</text>
      <text class="t3 mono" x="500" y="418">contracts:check · permissions:check</text>
    </svg>
  </DiagramFrame>
</template>
