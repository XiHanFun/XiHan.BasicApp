<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="发件箱派发：发送记录与收件箱随业务同一事务写入，提交后才推送与唤醒发送循环；记录先经条件更新领到才发，失败按次数退避重排，次数用尽记失败" :width="900" :min-width="720">
    <svg viewBox="0 0 900 356" role="img" aria-label="邮件、短信与机器人消息的派发流程">
      <defs>
        <marker id="pmd-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pmd-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pmd-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pmd-ad" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-danger" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 上排：调用、工作单元、提交、推送 -->
      <rect class="n" x="20" y="24" width="180" height="72" rx="8" />
      <text class="t bold c" x="110" y="48">业务调用</text>
      <text class="t2 c mono" x="110" y="68">notifications.publish</text>
      <text class="t3 c" x="110" y="86">或别的包经 IMessageSender</text>

      <rect class="n-brand" x="240" y="24" width="300" height="72" rx="8" />
      <text class="t bold c" x="390" y="48">调用的工作单元</text>
      <text class="t2 c" x="390" y="68">写收件箱条目（站内）</text>
      <text class="t2 c" x="390" y="86">写发送记录：排队中（邮件、短信、机器人）</text>

      <rect class="n" x="580" y="24" width="120" height="72" rx="8" />
      <text class="t bold c" x="640" y="52">提交</text>
      <text class="t3 c" x="640" y="74">回滚即都不写</text>

      <rect class="n-soft" x="730" y="24" width="150" height="72" rx="8" />
      <text class="t bold c" x="805" y="52">实时推送</text>
      <text class="t2 c mono" x="805" y="74">ReceiveNotification</text>

      <line class="l" x1="200" y1="60" x2="238" y2="60" marker-end="url(#pmd-a)" />
      <line class="l-brand" x1="540" y1="60" x2="578" y2="60" marker-end="url(#pmd-ab)" />
      <line class="l" x1="700" y1="60" x2="728" y2="60" marker-end="url(#pmd-a)" />

      <!-- 唤醒 -->
      <path class="l-brand" d="M640 96 V144 H295 V182" marker-end="url(#pmd-ab)" />
      <text class="t3" x="304" y="136">唤醒本实例的发送循环；各实例另按 DispatchInterval 轮询</text>

      <!-- 下排：状态 -->
      <rect class="n-gray" x="20" y="184" width="120" height="52" rx="8" />
      <text class="t bold c" x="80" y="206">已取消</text>
      <text class="t2 c mono" x="80" y="226">Cancelled</text>

      <rect class="n" x="230" y="184" width="130" height="52" rx="8" />
      <text class="t bold c" x="295" y="206">排队中</text>
      <text class="t2 c mono" x="295" y="226">Pending</text>

      <rect class="n-brand" x="490" y="184" width="130" height="52" rx="8" />
      <text class="t bold c" x="555" y="206">发送中</text>
      <text class="t2 c mono" x="555" y="226">Sending</text>

      <rect class="n-green" x="750" y="184" width="130" height="52" rx="8" />
      <text class="t bold c" x="815" y="206">已发送</text>
      <text class="t2 c mono" x="815" y="226">Success</text>

      <rect class="n-danger" x="750" y="270" width="130" height="52" rx="8" />
      <text class="t bold c" x="815" y="292">失败</text>
      <text class="t2 c mono" x="815" y="312">Failed</text>

      <!-- 状态迁移 -->
      <line class="l" x1="230" y1="210" x2="142" y2="210" marker-end="url(#pmd-a)" />
      <text class="t3 c" x="185" y="202">取消</text>

      <line class="l-brand" x1="360" y1="210" x2="488" y2="210" marker-end="url(#pmd-ab)" />
      <text class="t3 c" x="424" y="196">条件更新领取</text>
      <text class="t3 c" x="424" y="226">多实例只一个领到</text>

      <line class="l-green" x1="620" y1="210" x2="748" y2="210" marker-end="url(#pmd-ag)" />
      <text class="t3 c" x="684" y="202">发出成功</text>

      <path class="l-warn" d="M555 236 V268 H295 V238" marker-end="url(#pmd-a)" />
      <text class="t3 c" x="425" y="284">失败：第 n 次等 n × RetryDelay 后重排</text>

      <path class="l-danger" d="M620 228 L680 296 H748" marker-end="url(#pmd-ad)" />
      <text class="t3" x="652" y="324">MaxAttempts 用尽</text>

      <text class="t3" x="20" y="346">启动时：发送中超过 StuckAfter（缺省 10 分钟）的记录改回排队中，接着发</text>
    </svg>
  </DiagramFrame>
</template>
