<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="前端分四层：src 只向下引用 packages，packages 不得反向引用 src（lint 拦截）；接口、权限码与推送方法名只从生成的 ~/contracts 取" :min-width="640">
    <div class="xd-layer">
      <div class="xd-layer-label">应用层<small>src（@）</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>业务模块</strong><small>modules/&lt;包&gt;：views/**、locales、setup.ts</small></div>
        <div class="xd-node is-brand"><strong>启动装配</strong><small>main.ts、app/context.ts 注入壳层要的接口实现</small></div>
        <div class="xd-node is-brand"><strong>静态路由</strong><small>router/routes.ts：主布局、个人中心、控制中心</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">壳层与通用能力<small>packages（~）</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>壳与导航</strong><small>layouts、router、stores</small></div>
        <div class="xd-node"><strong>页面能力</strong><small>components（SchemaPage、XEditModal）、hooks、composables</small></div>
        <div class="xd-node"><strong>基础设施</strong><small>request、files、locales、design、iconify</small></div>
        <div class="xd-node"><strong>设计器接线</strong><small>designers、printing、reporting</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">契约层<small>~/contracts</small></div>
      <div class="xd-row">
        <div class="xd-node is-muted"><strong>后端导出</strong><small>contracts export → contracts/<wbr>openapi.json、realtime.json</small></div>
        <div class="xd-arrow is-brand" />
        <div class="xd-node is-green"><strong>生成物（入库）</strong><small>types、operations、permissions、enums、realtime</small></div>
        <div class="xd-node"><strong>手写适配</strong><small>paging.ts：SchemaPage 查询 ↔ PageRequest</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">组件库<small>XiHan.UI</small></div>
      <div class="xd-row">
        <div class="xd-node is-purple"><strong>Vue 组件</strong><small>@xihan-ui/vue，模板里的 Xh* 按需解析</small></div>
        <div class="xd-node is-purple"><strong>令牌与皮肤</strong><small>@xihan-ui/tokens、@xihan-ui/styles</small></div>
        <div class="xd-node is-purple"><strong>Web Components</strong><small>设计器与它的零件</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
