<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="页面引导的流程：三处登记章节，自动播放等时机齐了再量目标，裁掉此刻看不见的步骤后把没看过的章节连成一串；重看入口跳过「没看过」的判断" :width="760" :min-width="610">
    <svg viewBox="0 0 760 414" role="img" aria-label="页面引导从登记到播放与记录的流程">
      <defs>
        <marker id="fugf-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fugf-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fugf-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 登记 -->
      <rect class="n-soft" x="16" y="16" width="232" height="56" rx="8" />
      <text class="t bold c" x="132" y="40">壳层</text>
      <text class="t2 c" x="132" y="60">界面导览 · 键 shell</text>

      <rect class="n-soft" x="264" y="16" width="232" height="56" rx="8" />
      <text class="t bold c" x="380" y="40">SchemaPage 自动登记</text>
      <text class="t2 c" x="380" y="60">列表页 schema + 业务页 page:&lt;页面码&gt;</text>

      <rect class="n-soft" x="512" y="16" width="232" height="56" rx="8" />
      <text class="t bold c mono" x="628" y="40">usePageGuide</text>
      <text class="t2 c" x="628" y="60">非列表页 · 键 page:&lt;页面码&gt;</text>

      <path class="l" d="M132 72 V86 H628 V72" />
      <line class="l" x1="380" y1="72" x2="380" y2="98" marker-end="url(#fugf-a)" />

      <rect class="n" x="200" y="100" width="360" height="48" rx="8" />
      <text class="t bold c mono" x="380" y="120">useGuideStore</text>
      <text class="t2 c" x="380" y="139">章节登记 · 看过的记录（偏好场景、键 guide）</text>

      <!-- 时机 -->
      <rect class="n-warn" x="16" y="172" width="470" height="72" rx="8" />
      <text class="t bold" x="32" y="194">等时机（自动播放）</text>
      <text class="t2" x="32" y="214">记录已读到 · 欢迎层判完且关着 · 公告处理完 · 未锁屏</text>
      <text class="t2" x="32" y="232">页面就绪（首批数据回来、设置摆好）· 进场动画播完（最多等 1 秒）</text>
      <line class="l" x1="250" y1="148" x2="250" y2="170" marker-end="url(#fugf-a)" />

      <!-- 重看入口 -->
      <rect class="n-purple" x="510" y="172" width="234" height="72" rx="8" />
      <text class="t bold" x="526" y="194">重看入口</text>
      <text class="t2" x="526" y="214">标签栏、命令面板、项目概览页</text>
      <text class="t3" x="526" y="232">不论看过没有，从头播</text>
      <path class="l" d="M540 148 V160 H627 V170" marker-end="url(#fugf-a)" />

      <!-- 落到界面 -->
      <rect class="n" x="16" y="268" width="470" height="52" rx="8" />
      <text class="t bold" x="32" y="289">落到此刻的界面上</text>
      <text class="t2" x="32" y="308">去掉条件不成立、目标看不见的步骤；一个目标都指不到的章整章不播</text>
      <line class="l" x1="250" y1="244" x2="250" y2="266" marker-end="url(#fugf-a)" />
      <path class="l" d="M627 244 V284 H488" marker-end="url(#fugf-a)" />

      <!-- 播放 -->
      <rect class="n-brand" x="16" y="344" width="470" height="52" rx="8" />
      <text class="t bold" x="32" y="365">连成一串播放（XiHan.UI 的 Tour）</text>
      <text class="t2" x="32" y="384">没看过的界面导览 → 列表页通用一章 → 本页业务一章</text>
      <line class="l-brand" x1="250" y1="320" x2="250" y2="342" marker-end="url(#fugf-ab)" />

      <!-- 结局 -->
      <rect class="n-green" x="530" y="296" width="214" height="58" rx="8" />
      <text class="t bold" x="546" y="316">看完、跳过、Esc、关掉</text>
      <text class="t3" x="546" y="333">这一串记成看过（按章记版本）</text>
      <text class="t3" x="546" y="348">跳过后离开本页前不再自动播放</text>

      <rect class="n-gray" x="530" y="362" width="214" height="40" rx="8" />
      <text class="t bold" x="546" y="380">中途换了页面</text>
      <text class="t3" x="546" y="395">收起，不记，下次进来再播</text>

      <line class="l-green" x1="486" y1="356" x2="528" y2="326" marker-end="url(#fugf-ag)" />
      <line class="l" x1="486" y1="384" x2="528" y2="384" marker-end="url(#fugf-a)" />
    </svg>
  </DiagramFrame>
</template>
