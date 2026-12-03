<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="左：TLS 1.3 握手后浏览器与反向代理之间是加密的 HTTPS，代理解密后用明文 HTTP 转给后端，并用转发头告诉后端原始协议；右：服务器发出站点证书与中间证书，浏览器一路验证到自己内置的根 CA" :min-width="610">
    <svg viewBox="0 0 760 500" role="img" aria-label="TLS 握手、在反向代理处终止 TLS，以及证书链与 ACME 签发">
      <defs>
        <marker id="ctls-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="ctls-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="ctls-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 泳道 -->
      <rect class="n-soft" x="10" y="12" width="140" height="38" rx="8" />
      <text class="t bold c m" x="80" y="31">浏览器</text>
      <rect class="n-brand" x="220" y="12" width="150" height="38" rx="8" />
      <text class="t bold c m" x="295" y="31">反向代理（持证书）</text>
      <rect class="n" x="420" y="12" width="110" height="38" rx="8" />
      <text class="t bold c m" x="475" y="31">后端 9710</text>
      <line class="l dash" x1="80" y1="50" x2="80" y2="492" />
      <line class="l dash" x1="295" y1="50" x2="295" y2="492" />
      <line class="l dash" x1="475" y1="50" x2="475" y2="492" />

      <!-- ① ClientHello -->
      <text class="t2 c" x="187" y="72">① ClientHello</text>
      <line class="l" x1="80" y1="82" x2="293" y2="82" marker-end="url(#ctls-a)" />
      <text class="t3 c" x="187" y="98">版本、密码套件、密钥共享、SNI 域名</text>

      <!-- ② ServerHello -->
      <text class="t2 c" x="187" y="124">② ServerHello、证书链、签名、Finished</text>
      <line class="l" x1="295" y1="134" x2="82" y2="134" marker-end="url(#ctls-a)" />
      <text class="t3 c" x="187" y="150">从这里起握手内容已加密，只需一个往返</text>

      <!-- ③ 校验证书 -->
      <rect class="n" x="10" y="164" width="150" height="60" rx="6" />
      <text class="t2 c" x="85" y="184">③ 校验证书</text>
      <text class="t3 c" x="85" y="201">链到受信根、域名匹配</text>
      <text class="t3 c" x="85" y="216">在有效期内、签名正确</text>

      <!-- ④ Finished -->
      <text class="t2 c" x="230" y="200">④ Finished</text>
      <line class="l" x1="160" y1="210" x2="293" y2="210" marker-end="url(#ctls-a)" />
      <text class="t3 c" x="230" y="234">双方得到同一把会话密钥</text>

      <!-- ⑤ HTTPS 请求 -->
      <text class="t2 c tb" x="187" y="262">⑤ HTTPS 请求（加密）</text>
      <line class="l-brand thick" x1="80" y1="272" x2="293" y2="272" marker-end="url(#ctls-ab)" />
      <text class="t3 c" x="187" y="290">请求行、请求头、正文都在加密层内</text>

      <!-- ⑥ 代理解密 -->
      <rect class="n-brand" x="215" y="304" width="160" height="62" rx="6" />
      <text class="t2 c" x="295" y="324">⑥ 解密，按路径转发</text>
      <text class="t3 c" x="295" y="341">追加 X-Forwarded-For</text>
      <text class="t3 c" x="295" y="356">X-Forwarded-Proto: https</text>

      <!-- ⑦ 明文转给后端 -->
      <text class="t2 c" x="385" y="384">⑦ 内网 HTTP</text>
      <line class="l" x1="375" y1="394" x2="473" y2="394" marker-end="url(#ctls-a)" />

      <!-- ⑧ 后端还原 -->
      <rect class="n-green" x="410" y="406" width="130" height="54" rx="6" />
      <text class="t2 c" x="475" y="426">⑧ 认可转发头</text>
      <text class="t3 c" x="475" y="444">还原协议与客户端 IP</text>

      <!-- ⑨ 响应 -->
      <text class="t3 c" x="277" y="474">⑨ 响应经代理加密后返回</text>
      <line class="l-green dash" x1="475" y1="484" x2="82" y2="484" marker-end="url(#ctls-ag)" />

      <!-- 右：证书链 -->
      <rect class="zone" x="552" y="12" width="202" height="480" rx="10" />
      <text class="t2 bold" x="566" y="34">证书链与签发</text>

      <rect class="n-green" x="566" y="46" width="174" height="50" rx="6" />
      <text class="t bold c" x="653" y="66">根 CA</text>
      <text class="t3 c" x="653" y="85">预装在系统与浏览器里</text>
      <line class="l" x1="653" y1="96" x2="653" y2="120" marker-end="url(#ctls-a)" />
      <text class="t3" x="661" y="112">签发</text>

      <rect class="n-soft" x="566" y="122" width="174" height="50" rx="6" />
      <text class="t bold c" x="653" y="142">中间 CA</text>
      <text class="t3 c" x="653" y="161">根 CA 离线，日常由它签发</text>
      <line class="l" x1="653" y1="172" x2="653" y2="196" marker-end="url(#ctls-a)" />
      <text class="t3" x="661" y="188">签发</text>

      <rect class="n-brand" x="566" y="198" width="174" height="64" rx="6" />
      <text class="t bold c" x="653" y="218">站点证书</text>
      <text class="t3 c mono" x="653" y="236">admin.example.com</text>
      <text class="t3 c" x="653" y="253">域名、公钥、有效期</text>

      <text class="t3" x="566" y="284">服务器发出：站点证书 + 中间证书</text>
      <text class="t3" x="566" y="300">浏览器验到自己内置的根 CA</text>

      <rect class="n-warn" x="566" y="316" width="174" height="160" rx="6" />
      <text class="t bold c" x="653" y="338">ACME 自动签发</text>
      <text class="t3" x="578" y="360">① 账户向 CA 申请某个域名</text>
      <text class="t3" x="578" y="380">② CA 下发质询，证明控制权：</text>
      <text class="t3" x="590" y="397">HTTP-01：80 端口放指定文件</text>
      <text class="t3" x="590" y="413">DNS-01：加一条 TXT 记录</text>
      <text class="t3" x="578" y="434">③ 验证通过，签发证书</text>
      <text class="t3" x="578" y="454">④ 到期前自动续期</text>
    </svg>
  </DiagramFrame>
</template>
