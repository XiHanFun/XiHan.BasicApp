<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="main.ts 的启动顺序：先装配与登记（不发业务请求），再注入请求层与壳层接口；已登录时 router.isReady() 让首次导航先过守卫，菜单装成路由之后才挂载" :min-width="720">
    <div class="xd-row fe-boot">
      <div class="xd-group">
        <div class="xd-group-title">装配</div>
        <div class="xd-col">
          <div class="xd-node"><strong>离线图标集</strong><small>setupIconifyOffline</small></div>
          <div class="xd-node"><strong>应用、Pinia、i18n</strong><small>createApp、createPinia、setupI18n</small></div>
          <div class="xd-node"><strong>附加语言</strong><small>registerLanguages（src/languages）</small></div>
          <div class="xd-node is-brand"><strong>模块 setup.ts</strong><small>文案、壳层扩展、看板小组件、视图来源</small></div>
        </div>
      </div>
      <div class="xd-arrow" />
      <div class="xd-group">
        <div class="xd-group-title">注入</div>
        <div class="xd-col">
          <div class="xd-node"><strong>请求层</strong><small>configureRequest：前缀、令牌、区域、错误钩子</small></div>
          <div class="xd-node"><strong>首屏文案</strong><small>setLocale</small></div>
          <div class="xd-node is-brand"><strong>壳层接口实现</strong><small>registerApplicationContext(router)</small></div>
          <div class="xd-node"><strong>站点与品牌</strong><small>site.load：名称、Logo、页脚</small></div>
        </div>
      </div>
      <div class="xd-arrow" />
      <div class="xd-group">
        <div class="xd-group-title">首次导航（守卫）</div>
        <div class="xd-col">
          <div class="xd-node is-green"><strong>取权限与菜单</strong><small>auth.permissions</small></div>
          <div class="xd-node is-green"><strong>装动态路由</strong><small>prepareViewSources → addRoute</small></div>
          <div class="xd-node"><strong>固定标签与偏好</strong><small>syncAffixTabs、拉取后端偏好</small></div>
        </div>
      </div>
      <div class="xd-arrow is-brand" />
      <div class="xd-node is-brand fe-boot-mount"><strong>挂载</strong><small>app.mount('#app')</small></div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.fe-boot > .xd-group {
  flex: 1 1 0;
}

.fe-boot-mount {
  flex: 0 0 120px;
  align-self: center;
}
</style>
