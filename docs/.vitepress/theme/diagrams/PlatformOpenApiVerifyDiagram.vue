<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="签名开放接口一次调用的校验顺序：先查便宜的（请求头、时间窗、凭证），再读请求体算签名，全部通过才占用随机串防重放；之后按凭证计额度，最后才进 open.* 操作。任何一步失败都直接返回，不进后续阶段，但开放接口日志照记" :width="900" :min-width="720">
    <svg viewBox="0 0 900 372" role="img" aria-label="签名开放接口的验签顺序">
      <defs>
        <marker id="pov-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pov-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pov-ad" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-danger" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <text class="t2" x="16" y="28">Authenticate 阶段：RequestSigningMiddleware（只对 open.* 操作）</text>

      <!-- 第一排 -->
      <rect class="n" x="16" y="44" width="150" height="58" rx="8" />
      <text class="t2 bold c" x="91" y="66">请求头</text>
      <text class="t3 c mono" x="91" y="86">X-Access-Key 等四个</text>

      <rect class="n" x="196" y="44" width="150" height="58" rx="8" />
      <text class="t2 bold c" x="271" y="66">时间窗</text>
      <text class="t3 c" x="271" y="86">与服务端相差 ≤ 300 秒</text>

      <rect class="n" x="376" y="44" width="150" height="58" rx="8" />
      <text class="t2 bold c" x="451" y="66">凭证</text>
      <text class="t3 c" x="451" y="86">启用、归属人账号正常</text>

      <rect class="n" x="556" y="44" width="150" height="58" rx="8" />
      <text class="t2 bold c" x="631" y="66">IP 白名单</text>
      <text class="t3 c" x="631" y="86">设了才核对</text>

      <rect class="n" x="736" y="44" width="150" height="58" rx="8" />
      <text class="t2 bold c" x="811" y="66">算法</text>
      <text class="t3 c" x="811" y="86">以凭证的设置为准</text>

      <line class="l" x1="166" y1="73" x2="194" y2="73" marker-end="url(#pov-a)" />
      <line class="l" x1="346" y1="73" x2="374" y2="73" marker-end="url(#pov-a)" />
      <line class="l" x1="526" y1="73" x2="554" y2="73" marker-end="url(#pov-a)" />
      <line class="l" x1="706" y1="73" x2="734" y2="73" marker-end="url(#pov-a)" />

      <!-- 第二排 -->
      <rect class="n" x="736" y="150" width="150" height="58" rx="8" />
      <text class="t2 bold c" x="811" y="172">请求体</text>
      <text class="t3 c" x="811" y="192">读原文、超限拒绝、解密</text>

      <rect class="n" x="556" y="150" width="150" height="58" rx="8" />
      <text class="t2 bold c" x="631" y="172">内容签名</text>
      <text class="t3 c mono" x="631" y="192">X-Content-Sign</text>

      <rect class="n-brand" x="376" y="150" width="150" height="58" rx="8" />
      <text class="t2 bold c" x="451" y="172">请求签名</text>
      <text class="t3 c" x="451" y="192">HMAC，恒定时间比较</text>

      <rect class="n-brand" x="196" y="150" width="150" height="58" rx="8" />
      <text class="t2 bold c" x="271" y="172">占用随机串</text>
      <text class="t3 c" x="271" y="192">保留 2 × 时间窗</text>

      <rect class="n-warn" x="16" y="150" width="150" height="58" rx="8" />
      <text class="t2 bold c" x="91" y="172">调用额度</text>
      <text class="t3 c" x="91" y="192">Authorize 阶段开头</text>

      <path class="l" d="M811 102 V148" marker-end="url(#pov-a)" />
      <line class="l" x1="736" y1="179" x2="708" y2="179" marker-end="url(#pov-a)" />
      <line class="l" x1="556" y1="179" x2="528" y2="179" marker-end="url(#pov-a)" />
      <line class="l-brand" x1="376" y1="179" x2="348" y2="179" marker-end="url(#pov-ab)" />
      <line class="l" x1="196" y1="179" x2="168" y2="179" marker-end="url(#pov-a)" />

      <!-- 操作 -->
      <rect class="n-green" x="16" y="246" width="330" height="48" rx="8" />
      <text class="t2 bold c" x="181" y="266">open.* 操作（不要求登录，事务照常）</text>
      <text class="t3 c" x="181" y="284">成功响应带签名，加密调用的换成信封</text>
      <line class="l-green" x1="91" y1="208" x2="91" y2="244" />

      <!-- 失败 -->
      <rect class="n-danger" x="396" y="246" width="490" height="96" rx="8" />
      <text class="t2 bold" x="412" y="268">失败即返回（不进后续阶段）</text>
      <text class="t3" x="412" y="290">400：随机串或时间戳格式不对、算法不符、请求体超限或解不开</text>
      <text class="t3" x="412" y="310">403：缺请求头、超出时间窗、凭证无效、IP 不在白名单、签名不符</text>
      <text class="t3" x="412" y="330">409：随机串已用过（重放）　429：超出凭证额度，带 Retry-After</text>

      <text class="t3" x="16" y="318">随机串最后才占用：伪造的请求过不了签名，</text>
      <text class="t3" x="16" y="336">占不掉正常请求的随机串</text>
    </svg>
  </DiagramFrame>
</template>
