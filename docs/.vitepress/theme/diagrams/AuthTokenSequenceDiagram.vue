<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="登录、调用、刷新与吊销：访问令牌自包含、由框架校验，会话门禁按 sid 核对会话仍有效；刷新令牌每用一次换一张，吊销即刻让门禁拒绝" :min-width="640">
    <svg viewBox="0 0 790 650" role="img" aria-label="令牌与会话的时序">
      <defs>
        <marker id="ats-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="ats-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="ats-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="ats-ad" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-danger" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 参与方 -->
      <rect class="n-brand" x="10" y="12" width="160" height="46" rx="8" />
      <text class="t bold c" x="90" y="32">前端</text>
      <text class="t3 c" x="90" y="50">浏览器或其他客户端</text>

      <rect class="n" x="220" y="12" width="160" height="46" rx="8" />
      <text class="t bold c" x="300" y="32">内核管道</text>
      <text class="t3 c" x="300" y="50">JWT 校验 · 会话门禁</text>

      <rect class="n" x="430" y="12" width="160" height="46" rx="8" />
      <text class="t bold c" x="510" y="32">Identity 操作</text>
      <text class="t3 c mono" x="510" y="50">auth.*</text>

      <rect class="n-soft" x="620" y="12" width="160" height="46" rx="8" />
      <text class="t bold c" x="700" y="32">平台库 · 共享缓存</text>
      <text class="t3 c" x="700" y="50">会话表 · 门禁缓存</text>

      <!-- 生命线 -->
      <line class="l dash" x1="90" y1="58" x2="90" y2="640" />
      <line class="l dash" x1="300" y1="58" x2="300" y2="640" />
      <line class="l dash" x1="510" y1="58" x2="510" y2="640" />
      <line class="l dash" x1="700" y1="58" x2="700" y2="640" />

      <!-- 登录 -->
      <rect class="n-gray" x="10" y="68" width="770" height="20" rx="4" />
      <text class="t2 bold" x="20" y="82">登录</text>

      <line class="l-brand" x1="90" y1="110" x2="508" y2="110" marker-end="url(#ats-ab)" />
      <text class="t2" x="100" y="104"><tspan class="mono">auth.login</tspan>（账号、密码）</text>

      <rect class="n-warn" x="420" y="118" width="180" height="46" rx="6" />
      <text class="t2 c" x="510" y="136">节流 → 验证码 → 密码</text>
      <text class="t2 c" x="510" y="154">→ 双因素 → 登录守卫</text>

      <line class="l" x1="510" y1="186" x2="698" y2="186" marker-end="url(#ats-a)" />
      <text class="t2" x="520" y="180">开会话，只存刷新令牌散列</text>

      <line class="l-green dash" x1="508" y1="214" x2="92" y2="214" marker-end="url(#ats-ag)" />
      <text class="t2" x="310" y="208">访问令牌 + 刷新令牌</text>

      <!-- 调用 -->
      <rect class="n-gray" x="10" y="232" width="770" height="20" rx="4" />
      <text class="t2 bold" x="20" y="246">调用业务操作</text>

      <line class="l-brand" x1="90" y1="274" x2="298" y2="274" marker-end="url(#ats-ab)" />
      <text class="t2 mono" x="100" y="268">Authorization: Bearer</text>

      <line class="l" x1="300" y1="302" x2="698" y2="302" marker-end="url(#ats-a)" />
      <text class="t2" x="310" y="296">按 sid 核对会话（缓存 30 秒）</text>
      <text class="t3" x="310" y="328">通过后进入租户、授权与业务处理</text>

      <!-- 刷新 -->
      <rect class="n-gray" x="10" y="348" width="770" height="20" rx="4" />
      <text class="t2 bold" x="20" y="362">访问令牌到期</text>

      <line class="l-brand" x1="90" y1="390" x2="508" y2="390" marker-end="url(#ats-ab)" />
      <text class="t2" x="100" y="384"><tspan class="mono">auth.refresh</tspan>（刷新令牌）</text>

      <line class="l" x1="510" y1="418" x2="698" y2="418" marker-end="url(#ats-a)" />
      <text class="t2" x="520" y="412">核对散列与安全戳</text>

      <line class="l" x1="510" y1="446" x2="698" y2="446" marker-end="url(#ats-a)" />
      <text class="t2" x="520" y="440">轮换刷新令牌、顺延会话</text>

      <line class="l-green dash" x1="508" y1="474" x2="92" y2="474" marker-end="url(#ats-ag)" />
      <text class="t2" x="310" y="468">新令牌对（旧刷新令牌作废）</text>

      <!-- 吊销 -->
      <rect class="n-gray" x="10" y="492" width="770" height="20" rx="4" />
      <text class="t2 bold" x="20" y="506">吊销：注销、改密、强制下线、停用账号等</text>

      <line class="l-danger" x1="510" y1="534" x2="698" y2="534" marker-end="url(#ats-ad)" />
      <text class="t2" x="520" y="528">标记吊销，清门禁缓存</text>

      <line class="l-danger dash" x1="508" y1="562" x2="92" y2="562" marker-end="url(#ats-ad)" />
      <text class="t2" x="310" y="556">实时推送 <tspan class="mono">ForceLogout</tspan></text>

      <line class="l" x1="90" y1="592" x2="298" y2="592" marker-end="url(#ats-a)" />
      <text class="t2" x="100" y="586">没收到推送的端再调用</text>

      <line class="l-danger dash" x1="298" y1="620" x2="92" y2="620" marker-end="url(#ats-ad)" />
      <text class="t2 mono" x="100" y="614">IDENTITY_DENIED_001</text>
    </svg>
  </DiagramFrame>
</template>
