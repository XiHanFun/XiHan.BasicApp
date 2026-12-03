<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一次调用里的数据范围判定：先看是谁在调用、取覆盖还是角色，再把部门展开成可见的用户，最后叠上业务维度；判定每次调用只算一次，套到查询上的是同一份结果" :min-width="720">
    <div class="xd-group">
      <div class="xd-group-title">谁在调用</div>
      <div class="xd-row">
        <div class="xd-node is-muted"><strong>平台侧</strong><small>用户与部门不受限</small></div>
        <div class="xd-node is-muted"><strong>主体不是用户账号</strong><small>主体 ID 不是用户主键：不受限</small></div>
        <div class="xd-node is-warn"><strong>插件主体（租户侧）</strong><small>批准了 <code>data-scope:all</code> 才不受限，否则什么都看不到</small></div>
        <div class="xd-node is-brand"><strong>租户侧的用户</strong><small>往下求值</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-group">
      <div class="xd-group-title">取哪份数据范围</div>
      <div class="xd-row">
        <div class="xd-node is-purple"><strong>有用户级覆盖</strong><small>只用覆盖，角色一概不看</small></div>
        <div class="xd-node"><strong>没有覆盖</strong><small>令牌里本侧启用的角色；一个都没有或任一为全部即不受限，否则各角色并集</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-group">
      <div class="xd-group-title">展开成可见的部门与用户</div>
      <div class="xd-row">
        <div class="xd-node"><strong>本部门</strong><small>本人归属的全部部门</small></div>
        <div class="xd-node"><strong>本部门及下级</strong><small>再按闭包表加上全部下级</small></div>
        <div class="xd-node"><strong>自定义</strong><small>指定的部门，各自可含下级</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-green"><strong>可见的用户</strong><small>这些部门的成员，总含本人</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-group">
      <div class="xd-group-title">叠上业务维度</div>
      <div class="xd-row">
        <div class="xd-node"><strong>管理员挑的键</strong><small>覆盖的取值；或每个角色都挑了的维度，键取并集</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-danger"><strong>维度自己收窄</strong><small><code>RestrictAsync</code> 给了范围即求交，如外部账号只看自己的主体</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-group">
      <div class="xd-group-title">套到查询上</div>
      <div class="xd-row">
        <div class="xd-node"><strong>列表</strong><small><code>ApplyDataScope</code>：归属人或部门在范围内</small></div>
        <div class="xd-node ads-creator"><strong>按创建人</strong><small><code>ApplyDataScopeByCreator</code></small></div>
        <div class="xd-node"><strong>按 ID 取单条</strong><small><code>Allows(userId)</code>，不在范围按找不到</small></div>
        <div class="xd-node is-brand"><strong>登记的实体</strong><small>仓储与直查按维度自动过滤</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.ads-creator {
  flex-grow: 1.15;
}
</style>
