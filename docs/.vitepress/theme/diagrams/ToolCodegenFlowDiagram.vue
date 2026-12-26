<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="从库表到代码：导入时按库结构推断配置，人工调整后检查、选模板、渲染；同一份产物可以预览、打包下载，或在开发环境直接写进项目，接线后走契约导出与生成。零代码运行时只按配置读数据，不生成代码" :width="800" :min-width="660">
    <svg viewBox="0 0 800 464" role="img" aria-label="代码生成从数据源到交付的流程">
      <defs>
        <marker id="tcg-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="tcg-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 第一行：数据源 → 导入 → 配置 -->
      <rect class="n" x="20" y="16" width="220" height="60" rx="8" />
      <text class="t bold" x="36" y="40">数据源</text>
      <text class="t3" x="36" y="60">主库，或五种库类型的外部库</text>
      <rect class="n" x="290" y="16" width="220" height="60" rx="8" />
      <text class="t bold" x="306" y="40">导入表</text>
      <text class="t3" x="306" y="60">读库结构，按类型与列名推断配置</text>
      <rect class="n-soft" x="560" y="16" width="220" height="60" rx="8" />
      <text class="t bold" x="576" y="40">表配置 + 列配置</text>
      <text class="t3" x="576" y="60">人工改过的字段，同步结构时保留</text>
      <line class="l" x1="240" y1="46" x2="288" y2="46" marker-end="url(#tcg-a)" />
      <line class="l" x1="510" y1="46" x2="558" y2="46" marker-end="url(#tcg-a)" />

      <!-- 第二行：检查 → 渲染；运行时 -->
      <path class="l-brand" d="M620 76 V98 H130 V118" marker-end="url(#tcg-ab)" />
      <line class="l" x1="720" y1="76" x2="720" y2="118" marker-end="url(#tcg-a)" />
      <rect class="n-soft" x="20" y="120" width="220" height="60" rx="8" />
      <text class="t bold" x="36" y="144">生成前检查</text>
      <text class="t3" x="36" y="164">命名、关联、树、主从、状态列</text>
      <rect class="n-brand" x="290" y="120" width="220" height="60" rx="8" />
      <text class="t bold" x="306" y="144">选模板 → Scriban 渲染</text>
      <text class="t3" x="306" y="164">启用的内置模板与自有模板</text>
      <rect class="n-gray" x="560" y="120" width="220" height="60" rx="8" />
      <text class="t bold" x="576" y="144">零代码运行时</text>
      <text class="t3" x="576" y="164">按配置只读查数据，不生成代码</text>
      <line class="l-brand" x1="240" y1="150" x2="288" y2="150" marker-end="url(#tcg-ab)" />

      <!-- 第三行：产物 -->
      <line class="l-brand" x1="400" y1="180" x2="400" y2="212" marker-end="url(#tcg-ab)" />
      <rect class="n" x="20" y="214" width="760" height="44" rx="8" />
      <text class="t c m" x="400" y="236">产物：每个文件带路径与写入方式（每次覆盖 / 只首次写），另有十种区域的文案与登记片段</text>

      <!-- 第四行：三种交付 -->
      <line class="l" x1="140" y1="258" x2="140" y2="288" marker-end="url(#tcg-a)" />
      <line class="l-brand" x1="400" y1="258" x2="400" y2="288" marker-end="url(#tcg-ab)" />
      <line class="l" x1="660" y1="258" x2="660" y2="288" marker-end="url(#tcg-a)" />
      <rect class="n-soft" x="20" y="290" width="240" height="64" rx="8" />
      <text class="t bold" x="36" y="314">预览</text>
      <text class="t3" x="36" y="334">返回全部文件，不打包、不记历史</text>
      <rect class="n-brand" x="280" y="290" width="240" height="64" rx="8" />
      <text class="t bold" x="296" y="314">打包下载（缺省）</text>
      <text class="t3 mono" x="296" y="334">_generated/ _manual/ _registration/</text>
      <text class="t3" x="296" y="348">存成 7 天的临时文件</text>
      <rect class="n-warn" x="540" y="290" width="240" height="64" rx="8" />
      <text class="t bold" x="556" y="314">写进项目</text>
      <text class="t3" x="556" y="334">只在 Development 且打开开关</text>
      <text class="t3" x="556" y="348">按配置的两个根目录落盘</text>

      <!-- 第五行：历史与接线 -->
      <line class="l" x1="400" y1="354" x2="400" y2="382" marker-end="url(#tcg-a)" />
      <path class="l" d="M580 354 V368 H460 V382" marker-end="url(#tcg-a)" />
      <rect class="n" x="280" y="384" width="240" height="64" rx="8" />
      <text class="t bold" x="296" y="408">生成历史</text>
      <text class="t3" x="296" y="428">成败都记：批次号、文件、模板、配置快照</text>

      <line class="l-brand" x1="700" y1="354" x2="700" y2="382" marker-end="url(#tcg-ab)" />
      <rect class="n-green" x="540" y="384" width="240" height="64" rx="8" />
      <text class="t bold" x="556" y="408">接进工程</text>
      <text class="t3" x="556" y="426">按登记片段接线，再导出与生成契约</text>
      <text class="t3 mono" x="556" y="442">contracts export → gen:contracts</text>
    </svg>
  </DiagramFrame>
</template>
