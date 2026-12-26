<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="授权码模式加 PKCE 的时序：授权码经浏览器传递，令牌只在客户端与授权服务器之间直接交换；code_verifier 不出客户端，截获授权码的人换不到令牌" :width="760" :min-width="610">
    <svg viewBox="0 0 760 490" role="img" aria-label="OAuth 2.0 授权码加 PKCE 的时序">
      <defs>
        <marker id="coa-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="coa-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="coa-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 泳道 -->
      <rect class="n-soft" x="10" y="12" width="180" height="38" rx="8" />
      <text class="t bold c m" x="100" y="31">用户与浏览器</text>
      <rect class="n-brand" x="270" y="12" width="180" height="38" rx="8" />
      <text class="t bold c m" x="360" y="31">客户端应用</text>
      <rect class="n-green" x="540" y="12" width="180" height="38" rx="8" />
      <text class="t bold c m" x="630" y="31">授权服务器</text>
      <line class="l dash" x1="100" y1="50" x2="100" y2="478" />
      <line class="l dash" x1="360" y1="50" x2="360" y2="478" />
      <line class="l dash" x1="630" y1="50" x2="630" y2="478" />

      <!-- ① 生成 PKCE -->
      <rect class="n" x="250" y="64" width="220" height="44" rx="6" />
      <text class="t2 c" x="360" y="82">① 生成随机的 code_verifier</text>
      <text class="t3 c" x="360" y="99">challenge = SHA-256 后 Base64URL</text>

      <!-- ② 跳转授权端点 -->
      <text class="t2 c" x="230" y="132">② 重定向到授权端点</text>
      <line class="l-brand" x1="360" y1="142" x2="102" y2="142" marker-end="url(#coa-ab)" />
      <text class="t3 c" x="365" y="166">GET /authorize?response_type=code&amp;scope=openid&amp;state=…&amp;code_challenge=…</text>
      <line class="l" x1="100" y1="176" x2="628" y2="176" marker-end="url(#coa-a)" />

      <!-- ③ 登录与同意 -->
      <rect class="n" x="520" y="190" width="220" height="44" rx="6" />
      <text class="t2 c" x="630" y="208">③ 用户登录并同意授权</text>
      <text class="t3 c" x="630" y="225">记下 code_challenge 与 nonce</text>

      <!-- ④ 回调 -->
      <text class="t2 c" x="365" y="258">④ 302 回到回调地址 ?code=…&amp;state=…</text>
      <line class="l" x1="630" y1="268" x2="102" y2="268" marker-end="url(#coa-a)" />
      <text class="t3 c" x="230" y="292">访问回调地址，客户端核对 state</text>
      <line class="l" x1="100" y1="302" x2="358" y2="302" marker-end="url(#coa-a)" />

      <!-- ⑤ 换令牌 -->
      <text class="t2 c" x="495" y="326">⑤ POST /token：code + code_verifier</text>
      <line class="l-brand" x1="360" y1="336" x2="628" y2="336" marker-end="url(#coa-ab)" />
      <rect class="n" x="520" y="348" width="220" height="44" rx="6" />
      <text class="t2 c" x="630" y="366">核对 verifier 与 challenge</text>
      <text class="t3 c" x="630" y="383">授权码只能用一次</text>

      <!-- ⑥ 返回令牌 -->
      <text class="t2 c" x="495" y="414">⑥ access_token · refresh_token · id_token</text>
      <line class="l-green" x1="630" y1="424" x2="362" y2="424" marker-end="url(#coa-ag)" />

      <!-- ⑦ 验证 -->
      <rect class="n" x="230" y="436" width="260" height="40" rx="6" />
      <text class="t2 c" x="360" y="452">⑦ 用 JWKS 公钥验证 id_token</text>
      <text class="t3 c" x="360" y="468">签名、签发者、受众、过期与 nonce</text>
    </svg>
  </DiagramFrame>
</template>
