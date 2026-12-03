<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="权限在后端判定：操作权限、数据范围与字段安全在每次调用时生效；前端只拿 auth.permissions 的结果决定显示什么，隐藏了按钮也不能代替后端授权" :min-width="660">
    <svg viewBox="0 0 820 372" role="img" aria-label="权限在前后端各在哪里判定">
      <defs>
        <marker id="fbpm-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 后端 -->
      <rect class="zone" x="12" y="12" width="796" height="124" rx="10" />
      <text class="t2" x="24" y="30">后端：安全边界，每次调用都校验</text>

      <rect class="n" x="26" y="40" width="180" height="84" rx="8" />
      <text class="t bold c" x="116" y="64">操作权限</text>
      <text class="t2 c" x="116" y="86">操作声明 Permission</text>
      <text class="t3 c" x="116" y="106">缺权限即拒绝</text>

      <rect class="n" x="222" y="40" width="180" height="84" rx="8" />
      <text class="t bold c" x="312" y="64">数据范围</text>
      <text class="t2 c" x="312" y="86">列表、详情、批量</text>
      <text class="t3 c" x="312" y="106">按本人的范围收窄</text>

      <rect class="n" x="418" y="40" width="180" height="84" rx="8" />
      <text class="t bold c" x="508" y="64">字段安全</text>
      <text class="t2 c" x="508" y="86">响应按规则打码</text>
      <text class="t3 c" x="508" y="106">受保护字段不能筛选排序</text>

      <rect class="n-brand" x="614" y="40" width="180" height="84" rx="8" />
      <text class="t bold c mono" x="704" y="64">auth.permissions</text>
      <text class="t2 c" x="704" y="86">权限码与菜单树</text>
      <text class="t3 c" x="704" y="106">是否平台侧、登录首页</text>

      <!-- 下发 -->
      <text class="t3" x="124" y="150">首次导航取一次，存进 auth store</text>
      <path class="l-brand" d="M704 124 V156 H116" />
      <line class="l-brand" x1="116" y1="156" x2="116" y2="202" marker-end="url(#fbpm-ab)" />
      <line class="l-brand" x1="312" y1="156" x2="312" y2="202" marker-end="url(#fbpm-ab)" />
      <line class="l-brand" x1="508" y1="156" x2="508" y2="202" marker-end="url(#fbpm-ab)" />
      <line class="l-brand" x1="704" y1="156" x2="704" y2="202" marker-end="url(#fbpm-ab)" />

      <!-- 前端 -->
      <rect class="zone" x="12" y="176" width="796" height="124" rx="10" />
      <text class="t2" x="24" y="194">前端：只决定显示什么</text>

      <rect class="n" x="26" y="204" width="180" height="84" rx="8" />
      <text class="t bold c" x="116" y="228">菜单与路由</text>
      <text class="t2 c" x="116" y="250">菜单树已按权限裁剪</text>
      <text class="t3 c" x="116" y="270">无权路由转到 403 页</text>

      <rect class="n" x="222" y="204" width="180" height="84" rx="8" />
      <text class="t bold c" x="312" y="228">按钮与操作</text>
      <text class="t2 c" x="312" y="250">permission 填权限码</text>
      <text class="t3 c" x="312" y="270">auth.can、usePermission</text>

      <rect class="n" x="418" y="204" width="180" height="84" rx="8" />
      <text class="t bold c" x="508" y="228">列与行</text>
      <text class="t2 c" x="508" y="250">字段 permission 隐藏列</text>
      <text class="t3 c" x="508" y="270">visible 看行上的能力位</text>

      <rect class="n-green" x="614" y="204" width="180" height="84" rx="8" />
      <text class="t bold c" x="704" y="228">显示</text>
      <text class="t2 c" x="704" y="250">原样显示打码后的值</text>
      <text class="t3 c" x="704" y="270">不还原、不复算规则</text>

      <!-- 构建时 -->
      <rect class="n-soft" x="12" y="316" width="796" height="44" rx="8" />
      <text class="t2 c m" x="410" y="338">构建时 pnpm permissions:check：源码里写的权限码必须在 ~/contracts 的 permissions.ts 里</text>
    </svg>
  </DiagramFrame>
</template>
