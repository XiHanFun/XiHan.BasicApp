<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="知识文档摄入时切块、嵌入后写进本侧的向量集合；提问时先在本侧集合检索，把命中的片段编号后交给模型，模型可以调用助手勾选的只读工具" :width="780" :min-width="640">
    <svg viewBox="0 0 780 436" role="img" aria-label="知识库检索增强生成的流程">
      <defs>
        <marker id="mar-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mar-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mar-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 摄入 -->
      <rect class="zone" x="16" y="16" width="748" height="134" rx="10" />
      <text class="t2" x="30" y="38">摄入：原文落库，切块嵌入后写向量库</text>
      <rect class="n" x="30" y="54" width="130" height="60" rx="8" />
      <text class="t bold c" x="95" y="78">知识文档</text>
      <text class="t3 c" x="95" y="98">原文落库，待索引</text>
      <rect class="n" x="200" y="54" width="130" height="60" rx="8" />
      <text class="t bold c" x="265" y="78">切块</text>
      <text class="t3 c" x="265" y="98">按字符数，块间重叠</text>
      <rect class="n" x="370" y="54" width="130" height="60" rx="8" />
      <text class="t bold c" x="435" y="78">嵌入</text>
      <text class="t3 c" x="435" y="98">嵌入提供商出向量</text>
      <rect class="n-soft" x="540" y="54" width="220" height="60" rx="8" />
      <text class="t bold c mono" x="650" y="78">knowledge.&lt;侧&gt;</text>
      <text class="t3 c" x="650" y="98">Qdrant 集合，平台与租户各一个</text>
      <line class="l" x1="160" y1="84" x2="198" y2="84" marker-end="url(#mar-a)" />
      <line class="l" x1="330" y1="84" x2="368" y2="84" marker-end="url(#mar-a)" />
      <line class="l-brand" x1="500" y1="84" x2="538" y2="84" marker-end="url(#mar-ab)" />
      <text class="t3" x="30" y="136">索引之后回写「已索引」或「失败」；向量不在数据库里，库与向量库要一起备份</text>

      <!-- 回答 -->
      <rect class="zone" x="16" y="166" width="748" height="254" rx="10" />
      <text class="t2" x="30" y="188">回答：先检索，再把片段交给模型</text>
      <rect class="n-brand" x="30" y="200" width="130" height="56" rx="8" />
      <text class="t bold c" x="95" y="223">提问</text>
      <text class="t3 c" x="95" y="243">助手会话或知识问答</text>
      <rect class="n" x="200" y="200" width="130" height="56" rx="8" />
      <text class="t bold c" x="265" y="223">嵌入提问</text>
      <text class="t3 c" x="265" y="243">与摄入同一嵌入模型</text>
      <rect class="n" x="370" y="200" width="140" height="56" rx="8" />
      <text class="t bold c" x="440" y="223">检索本侧集合</text>
      <text class="t3 c" x="440" y="243">按相似度取前几段</text>
      <rect class="n-soft" x="550" y="200" width="210" height="56" rx="8" />
      <text class="t bold c" x="655" y="223">增强提示</text>
      <text class="t3 c" x="655" y="243">片段编号，答案里以 [n] 引用</text>
      <line class="l" x1="160" y1="228" x2="198" y2="228" marker-end="url(#mar-a)" />
      <line class="l" x1="330" y1="228" x2="368" y2="228" marker-end="url(#mar-a)" />
      <line class="l" x1="510" y1="228" x2="548" y2="228" marker-end="url(#mar-a)" />

      <rect class="n-warn" x="550" y="290" width="210" height="56" rx="8" />
      <text class="t bold c" x="655" y="313">护栏（发给模型之前）</text>
      <text class="t3 c" x="655" y="333">关键词与提示注入，缺省关</text>
      <rect class="n-brand" x="330" y="290" width="160" height="56" rx="8" />
      <text class="t bold c" x="410" y="313">聊天模型</text>
      <text class="t3 c" x="410" y="333">聊天提供商，流式产出</text>
      <rect class="n-green" x="30" y="290" width="150" height="56" rx="8" />
      <text class="t bold c" x="105" y="313">回复</text>
      <text class="t3 c" x="105" y="333">聊天里过敏感词再落库</text>
      <rect class="n" x="330" y="372" width="160" height="36" rx="6" />
      <text class="t3 c m" x="410" y="390">助手勾选的只读工具</text>

      <line class="l" x1="655" y1="256" x2="655" y2="288" marker-end="url(#mar-a)" />
      <line class="l" x1="550" y1="318" x2="492" y2="318" marker-end="url(#mar-a)" />
      <line class="l-green" x1="330" y1="318" x2="182" y2="318" marker-end="url(#mar-ag)" />
      <line class="l dash" x1="410" y1="348" x2="410" y2="370" marker-start="url(#mar-a)" marker-end="url(#mar-a)" />
      <text class="t3 e" x="402" y="364">以调用方身份</text>
      <text class="t3" x="30" y="396">检索失败即回复失败，不退化成纯模型回答</text>
    </svg>
  </DiagramFrame>
</template>
