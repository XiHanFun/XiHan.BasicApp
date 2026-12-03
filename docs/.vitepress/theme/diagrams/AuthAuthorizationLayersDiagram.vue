<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一次调用在管道里被逐层收窄：先认人，再看访问策略，然后由框架判定授予并经 Access 与套餐收窄，再按权限条件精确判定；数据范围与字段安全在处理与响应时套用。任何一层不过即结束调用" :min-width="720">
    <div class="xd-layer">
      <div class="xd-layer-label">Authenticate<small>认人</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>JWT 校验</strong><small>框架：签名、签发者、受众、有效期</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>会话门禁</strong><small>会话仍有效、没锁定</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">Tenant<small>与权限无关的入口规则</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>租户解析</strong><small>只认令牌的 <code>tenant</code></small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-warn"><strong>登录封禁 · 访问策略</strong><small>平台层 → 租户层；含限流</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">Authorize<small>权限码</small></div>
      <div class="xd-col">
        <div class="xd-row">
          <div class="xd-node is-brand"><strong>授予</strong><small>角色与用户的授予，上级角色与委托补充</small></div>
          <div class="xd-arrow" />
          <div class="xd-node is-danger"><strong>Access 收窄</strong><small>作用侧、模仿态、外部账号、Deny、有效期</small></div>
          <div class="xd-arrow" />
          <div class="xd-node is-danger"><strong>套餐门控</strong><small>租户主体与套餐白名单求交</small></div>
        </div>
        <div class="xd-row">
          <div class="xd-node"><strong>二次验证</strong><small>操作声明的 <code>StepUpMaxAge</code></small></div>
          <div class="xd-arrow" />
          <div class="xd-node is-purple"><strong>权限条件</strong><small>挂在授予上的 ABAC 条件</small></div>
          <div class="xd-arrow" />
          <div class="xd-node"><strong>二次验证规则</strong><small>运营加严</small></div>
        </div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">Handle<small>行与字段</small></div>
      <div class="xd-row">
        <div class="xd-node is-purple"><strong>字段安全门控</strong><small>按受保护字段筛选、排序或写只读字段即拒绝</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-green"><strong>操作执行</strong><small>查询处套数据范围与业务维度</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-purple"><strong>响应过滤</strong><small>按读取方式打码</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
