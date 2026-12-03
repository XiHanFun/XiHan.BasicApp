<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一次操作调用：生成的函数带上路由表交给 invoke，拼好地址、请求体与请求头发出；失败统一解成 ApiError，并按错误码触发 main.ts 注入的钩子，换令牌或二次验证通过后重放原调用" :min-width="660">
    <svg viewBox="0 0 820 320" role="img" aria-label="契约到请求的调用链">
      <defs>
        <marker id="fbrc-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fbrc-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="fbrc-ad" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-danger" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 请求方向 -->
      <rect class="n-brand" x="16" y="24" width="150" height="100" rx="8" />
      <text class="t bold c" x="91" y="52">页面</text>
      <text class="t2 c mono" x="91" y="76">configs.list(req)</text>
      <text class="t3 c" x="91" y="98">请求与响应类型来自契约</text>

      <rect class="n" x="188" y="24" width="172" height="100" rx="8" />
      <text class="t bold c mono" x="274" y="52">operations.ts</text>
      <text class="t2 c mono" x="274" y="76">routes 路由表</text>
      <text class="t3 c mono" x="274" y="98">POST /api/configs:list</text>

      <rect class="n" x="382" y="24" width="200" height="100" rx="8" />
      <text class="t bold c mono" x="482" y="52">invoke</text>
      <text class="t2 c" x="482" y="76">路由字段写进路径</text>
      <text class="t3 c" x="482" y="96">登记的查询串字段进查询串</text>
      <text class="t3 c" x="482" y="114">其余字段作 JSON 请求体</text>

      <rect class="n" x="604" y="24" width="200" height="100" rx="8" />
      <text class="t bold c" x="704" y="52">请求头</text>
      <text class="t3 c" x="704" y="76">Authorization: Bearer</text>
      <text class="t3 c" x="704" y="96">Accept-Language、traceparent</text>
      <text class="t3 c" x="704" y="114">xihan-deadline（截止时间）</text>

      <line class="l" x1="166" y1="74" x2="186" y2="74" marker-end="url(#fbrc-a)" />
      <line class="l" x1="360" y1="74" x2="380" y2="74" marker-end="url(#fbrc-a)" />
      <line class="l" x1="582" y1="74" x2="602" y2="74" marker-end="url(#fbrc-a)" />

      <!-- 后端与结果 -->
      <rect class="n-soft" x="604" y="156" width="200" height="60" rx="8" />
      <text class="t bold c" x="704" y="180">后端操作管道</text>
      <text class="t3 c" x="704" y="202">失败统一回 Problem Details</text>
      <line class="l" x1="704" y1="124" x2="704" y2="154" marker-end="url(#fbrc-a)" />

      <rect class="n-green" x="382" y="156" width="200" height="60" rx="8" />
      <text class="t bold c" x="482" y="180">成功</text>
      <text class="t3 c" x="482" y="202">返回响应 DTO，204 为空</text>
      <line class="l-green" x1="604" y1="186" x2="584" y2="186" marker-end="url(#fbrc-ag)" />
      <path class="l-green" d="M382 186 H91 V126" marker-end="url(#fbrc-ag)" />

      <rect class="n-danger" x="604" y="250" width="200" height="60" rx="8" />
      <text class="t bold c mono" x="704" y="274">ApiError</text>
      <text class="t3 c" x="704" y="294">code、status、detail、errors</text>
      <line class="l-danger" x1="704" y1="216" x2="704" y2="248" marker-end="url(#fbrc-ad)" />

      <!-- 钩子 -->
      <text class="t3" x="16" y="244">按 code 触发的钩子（main.ts 经 configureRequest 注入）</text>
      <rect class="n" x="16" y="250" width="134" height="60" rx="8" />
      <text class="t bold c" x="83" y="274">换令牌重放</text>
      <text class="t3 c" x="83" y="294">未认证、令牌被拒</text>
      <rect class="n" x="158" y="250" width="134" height="60" rx="8" />
      <text class="t bold c" x="225" y="274">二次验证</text>
      <text class="t3 c" x="225" y="294">通过后重放原调用</text>
      <rect class="n" x="300" y="250" width="134" height="60" rx="8" />
      <text class="t bold c" x="367" y="274">回登录页或锁屏</text>
      <text class="t3 c" x="367" y="294">会话失效、会话锁定</text>
      <rect class="n" x="442" y="250" width="134" height="60" rx="8" />
      <text class="t bold c" x="509" y="274">维护提示</text>
      <text class="t3 c" x="509" y="294">10 秒内只提示一次</text>
      <line class="l-danger" x1="604" y1="280" x2="578" y2="280" marker-end="url(#fbrc-ad)" />
    </svg>
  </DiagramFrame>
</template>
