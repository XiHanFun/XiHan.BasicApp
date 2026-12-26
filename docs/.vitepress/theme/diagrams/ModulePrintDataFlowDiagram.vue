<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="设计时，业务包登记数据源（字段契约与样例），设计器据此绑字段、存出模板；打印时，业务页面用自己的操作取数据、按编码解析模板，在浏览器里排版后交给打印对话框或本地打印客户端" :width="780" :min-width="640">
    <svg viewBox="0 0 780 400" role="img" aria-label="打印模板与数据源的数据流">
      <defs>
        <marker id="mpd-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mpd-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mpd-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 设计时 -->
      <rect class="zone" x="16" y="16" width="748" height="154" rx="10" />
      <text class="t2" x="30" y="38">设计时：数据源是契约，模板是版面</text>
      <rect class="n" x="30" y="60" width="150" height="64" rx="8" />
      <text class="t bold c" x="105" y="84">业务包 Configure</text>
      <text class="t3 c mono" x="105" y="106">AddPrintDataSource</text>
      <rect class="n" x="220" y="60" width="150" height="64" rx="8" />
      <text class="t bold c" x="295" y="84">数据源注册表</text>
      <text class="t3 c" x="295" y="106">启动时校验，插件合入</text>
      <rect class="n-brand" x="420" y="60" width="160" height="64" rx="8" />
      <text class="t bold c" x="500" y="84">打印设计器</text>
      <text class="t3 c" x="500" y="106">按字段绑定、样例预览</text>
      <rect class="n-soft" x="620" y="60" width="140" height="64" rx="8" />
      <text class="t bold c" x="690" y="84">打印模板</text>
      <text class="t3 c" x="690" y="106">版面 JSON，按编码存</text>
      <line class="l" x1="180" y1="92" x2="218" y2="92" marker-end="url(#mpd-a)" />
      <line class="l" x1="370" y1="92" x2="418" y2="92" marker-end="url(#mpd-a)" />
      <line class="l-brand" x1="580" y1="92" x2="618" y2="92" marker-end="url(#mpd-ab)" />
      <text class="t3" x="30" y="152">设计器经 print-data-sources.list 取目录，保存经 print-templates.create / update；平台存全局模板，租户存私有模板</text>

      <!-- 打印时 -->
      <rect class="zone" x="16" y="186" width="748" height="204" rx="10" />
      <text class="t2" x="30" y="208">打印时：数据由调用方取，模板按编码解析</text>
      <rect class="n-brand" x="30" y="256" width="140" height="60" rx="8" />
      <text class="t bold c" x="100" y="280">业务页面</text>
      <text class="t3 c mono" x="100" y="300">previewPrintByCode</text>
      <rect class="n" x="220" y="222" width="170" height="52" rx="8" />
      <text class="t bold c" x="305" y="243">业务操作取单据</text>
      <text class="t3 c" x="305" y="263">权限与数据范围照常</text>
      <rect class="n" x="220" y="300" width="170" height="52" rx="8" />
      <text class="t3 bold c mono" x="305" y="321">print-templates.resolve</text>
      <text class="t3 c" x="305" y="340">按编码与作用域取模板</text>
      <rect class="n-soft" x="440" y="258" width="140" height="56" rx="8" />
      <text class="t bold c" x="510" y="281">浏览器里排版</text>
      <text class="t3 c" x="510" y="301">模板 + 数据</text>
      <rect class="n-green" x="620" y="222" width="140" height="52" rx="8" />
      <text class="t bold c" x="690" y="243">浏览器打印对话框</text>
      <text class="t3 c" x="690" y="263">预览、另存 PDF</text>
      <rect class="n-green" x="620" y="300" width="140" height="52" rx="8" />
      <text class="t bold c" x="690" y="321">本地打印客户端</text>
      <text class="t3 c" x="690" y="340">本机 WebSocket 直打</text>

      <line class="l" x1="170" y1="276" x2="218" y2="250" marker-end="url(#mpd-a)" />
      <line class="l" x1="170" y1="296" x2="218" y2="324" marker-end="url(#mpd-a)" />
      <line class="l" x1="390" y1="250" x2="438" y2="278" marker-end="url(#mpd-a)" />
      <line class="l" x1="390" y1="324" x2="438" y2="296" marker-end="url(#mpd-a)" />
      <line class="l-green" x1="580" y1="278" x2="618" y2="250" marker-end="url(#mpd-ag)" />
      <line class="l-green" x1="580" y1="296" x2="618" y2="324" marker-end="url(#mpd-ag)" />
      <text class="t3" x="30" y="376">后端不取业务数据：打印数据由调用方传进来，只留在浏览器内存里</text>
    </svg>
  </DiagramFrame>
</template>
