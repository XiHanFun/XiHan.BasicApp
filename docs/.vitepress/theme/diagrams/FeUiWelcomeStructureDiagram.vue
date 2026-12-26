<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="欢迎页的结构：上半是出不出现的判断，下半是出现以后的四幕；任何一幕按 Esc 或跳过都直接关闭" :width="760" :min-width="610">
    <svg viewBox="0 0 760 420" role="img" aria-label="欢迎页的出现判断与四幕结构">
      <defs>
        <marker id="fuws-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fuws-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fuws-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 出不出现 -->
      <rect class="zone" x="12" y="12" width="736" height="168" rx="10" />
      <text class="t3" x="26" y="32">出不出现（useWelcomeStore.check）</text>

      <rect class="n" x="28" y="48" width="140" height="56" rx="8" />
      <text class="t bold c" x="98" y="72">进入壳层</text>
      <text class="t2 c" x="98" y="92">锁屏时解锁后再判断</text>

      <rect class="n" x="198" y="48" width="160" height="56" rx="8" />
      <text class="t bold c" x="278" y="72">开关与身份</text>
      <text class="t2 c" x="278" y="92">构建开关开着、非模仿登录</text>

      <rect class="n" x="388" y="48" width="160" height="56" rx="8" />
      <text class="t bold c" x="468" y="72">取版本线</text>
      <text class="t2 c" x="468" y="92">不高于当前版本的最新一条</text>

      <rect class="n-brand" x="578" y="48" width="154" height="56" rx="8" />
      <text class="t bold c" x="655" y="72">读账号记录</text>
      <text class="t2 c" x="655" y="92">没看过这条版本线才打开</text>

      <line class="l" x1="168" y1="76" x2="196" y2="76" marker-end="url(#fuws-a)" />
      <line class="l" x1="358" y1="76" x2="386" y2="76" marker-end="url(#fuws-a)" />
      <line class="l" x1="548" y1="76" x2="576" y2="76" marker-end="url(#fuws-a)" />

      <rect class="n-gray" x="198" y="128" width="534" height="36" rx="8" />
      <text class="t2 c m" x="465" y="146">任一步不满足、读不到记录或已经看过：这一次不出现</text>
      <line class="l dash" x1="278" y1="104" x2="278" y2="126" marker-end="url(#fuws-a)" />
      <line class="l dash" x1="468" y1="104" x2="468" y2="126" marker-end="url(#fuws-a)" />
      <line class="l dash" x1="655" y1="104" x2="655" y2="126" marker-end="url(#fuws-a)" />

      <!-- 出现以后 -->
      <rect class="zone" x="12" y="196" width="736" height="212" rx="10" />
      <text class="t3" x="26" y="216">出现以后（AppWelcome，背后的壳层不接操作；帮助中心 › 项目概览 › 新版亮点 可以重看）</text>

      <rect class="n-soft" x="28" y="232" width="160" height="88" rx="8" />
      <text class="t bold c" x="108" y="256">问候</text>
      <text class="t2 c" x="108" y="278">各国问候由沙粒聚散</text>
      <text class="t2 c" x="108" y="296">最后一句是界面语言</text>
      <text class="t3 c" x="108" y="312">减少动态效果时跳过</text>

      <rect class="n-soft" x="212" y="232" width="160" height="88" rx="8" />
      <text class="t bold c" x="292" y="256">欢迎主画面</text>
      <text class="t2 c" x="292" y="278">标志与主版本号聚散</text>
      <text class="t3 c" x="292" y="296">看看新变化 · 直接进入</text>

      <rect class="n-brand" x="396" y="232" width="160" height="88" rx="8" />
      <text class="t bold c" x="476" y="256">亮点导览</text>
      <text class="t2 c" x="476" y="278">章节屏领起，演示屏随后</text>
      <text class="t2 c" x="476" y="296">按页面、权限、条件裁剪</text>
      <text class="t3 c" x="476" y="312">一屏都没有时跳到收尾</text>

      <rect class="n-soft" x="580" y="232" width="152" height="88" rx="8" />
      <text class="t bold c" x="656" y="256">收尾</text>
      <text class="t3 c" x="656" y="278">开始使用 · 再看一遍</text>

      <line class="l" x1="188" y1="276" x2="210" y2="276" marker-end="url(#fuws-a)" />
      <line class="l-brand" x1="372" y1="276" x2="394" y2="276" marker-end="url(#fuws-ab)" />
      <line class="l" x1="556" y1="276" x2="578" y2="276" marker-end="url(#fuws-a)" />

      <rect class="n-green" x="212" y="350" width="520" height="44" rx="8" />
      <text class="t bold" x="228" y="368">关闭</text>
      <text class="t2" x="228" y="386">首次出现时把版本线记到账号上（偏好场景、键 welcome）；重看不读也不记</text>
      <line class="l-green dash" x1="292" y1="320" x2="292" y2="348" marker-end="url(#fuws-ag)" />
      <text class="t3 tg" x="300" y="338">直接进入</text>
      <line class="l-green" x1="656" y1="320" x2="656" y2="348" marker-end="url(#fuws-ag)" />
      <text class="t3 tg" x="664" y="338">开始使用</text>
    </svg>
  </DiagramFrame>
</template>
