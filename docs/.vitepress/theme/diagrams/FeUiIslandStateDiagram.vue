<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一条活动的状态流转：同一个 id 复用同一条；终态各停一段时间后移出（duration 可改），常驻状态要显式收尾；任何时候 dismiss() 立即移出" :width="760" :min-width="610">
    <svg viewBox="0 0 760 320" role="img" aria-label="灵动岛活动的状态流转">
      <defs>
        <marker id="fuis-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fuis-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 入口 -->
      <rect class="n-brand" x="16" y="40" width="176" height="52" rx="8" />
      <text class="t bold c mono" x="104" y="62">islandStart</text>
      <text class="t2 c" x="104" y="82">一件有始有终的事</text>

      <rect class="n-brand" x="16" y="134" width="176" height="52" rx="8" />
      <text class="t bold c" x="104" y="156">TaskProgress 推送</text>
      <text class="t3 c" x="104" y="176">后台任务，刷新后续上</text>

      <rect class="n-purple" x="16" y="228" width="176" height="52" rx="8" />
      <text class="t bold c mono" x="104" y="250">islandStatus</text>
      <text class="t2 c" x="104" y="270">要一直看得见的状态</text>

      <!-- 进行中与常驻 -->
      <rect class="n" x="226" y="40" width="150" height="52" rx="8" />
      <text class="t bold c" x="301" y="62">进行中 loading</text>
      <text class="t2 c" x="301" y="82">进度与标题可更新</text>

      <rect class="n" x="226" y="228" width="150" height="52" rx="8" />
      <text class="t bold c" x="301" y="250">常驻 persistent</text>
      <text class="t2 c" x="301" y="270">不倒计时、不自动消失</text>

      <!-- 终态 -->
      <rect class="n-green" x="420" y="110" width="170" height="120" rx="8" />
      <text class="t bold" x="436" y="134">终态（消息）</text>
      <text class="t2" x="436" y="156">success 停 1.6 秒</text>
      <text class="t2" x="436" y="176">error 停 3.2 秒</text>
      <text class="t2" x="436" y="196">info 停 2.4 秒</text>
      <text class="t3" x="436" y="216">悬停或展开时暂停计时</text>

      <!-- 移出 -->
      <rect class="n-gray" x="630" y="146" width="114" height="48" rx="8" />
      <text class="t bold c" x="687" y="168">移出岛</text>
      <text class="t2 c" x="687" y="186">消息最多 5 条</text>

      <!-- 连线 -->
      <line class="l" x1="192" y1="66" x2="224" y2="66" marker-end="url(#fuis-a)" />
      <path class="l" d="M192 160 H301 V94" marker-end="url(#fuis-a)" />
      <text class="t3" x="200" y="152">同 taskId 复用</text>
      <line class="l" x1="192" y1="254" x2="224" y2="254" marker-end="url(#fuis-a)" />
      <path class="l-green" d="M376 66 H505 V108" marker-end="url(#fuis-ag)" />
      <text class="t3 tg" x="384" y="58">success · error · info</text>
      <path class="l-green" d="M376 254 H505 V232" marker-end="url(#fuis-ag)" />
      <text class="t3 tg" x="384" y="272">success · info 收尾</text>
      <line class="l" x1="590" y1="170" x2="628" y2="170" marker-end="url(#fuis-a)" />
      <text class="t3 c" x="609" y="162">到时</text>

      <text class="t3" x="16" y="310">偏好里关掉灵动岛：进行中与常驻状态静默，终态改由轻提示（toast）呈现</text>
    </svg>
  </DiagramFrame>
</template>
