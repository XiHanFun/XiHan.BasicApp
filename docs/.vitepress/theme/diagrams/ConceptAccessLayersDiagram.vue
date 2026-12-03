<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一次调用依次经过的五层访问控制：前三层决定能不能调这个操作，后两层决定能看到哪些行、哪些列；任何一层拒绝即结束" :min-width="600">
    <div class="xd-layer">
      <div class="xd-layer-label">访问策略<small>ABAC · 能否进门</small></div>
      <div class="xd-row">
        <div class="xd-node is-purple"><strong>平台层、租户层的独立策略</strong><small>按来源地址、归属地、时段、客户端等属性判定，与持有什么权限无关</small><small>动作：拒绝、放行、只记录、限流</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">权限码<small>RBAC · 能否调这个操作</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>授予的来源</strong><small>会话激活的角色及其上级角色、用户直授、限时委托</small></div>
        <div class="xd-node is-danger"><strong>Deny</strong><small>用户上的压过一切授予；角色上的只拿走这个角色自己的授予</small></div>
        <div class="xd-node"><strong>收窄</strong><small>有效期、作用侧、租户套餐的白名单</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">权限条件<small>ABAC · 授予何时算数</small></div>
      <div class="xd-row">
        <div class="xd-node is-purple"><strong>挂在某个授予或拒绝上的条件</strong><small>例如「只在办公网段内」「只在工作日 9 点到 18 点」；不满足即不算持有</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">数据范围<small>能看哪些行</small></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>按归属人与部门过滤</strong><small>本人、本部门、本部门及下级、全部、自定义部门；用户级覆盖取代角色的范围</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">字段安全<small>能看、能改哪些列</small></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>按角色、用户或部门命中规则</strong><small>读取：明文、隐藏、全部遮盖、部分遮盖、散列、固定文本；写入：只读或可改</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
