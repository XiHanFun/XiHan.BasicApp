<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="左：业务包并列在 Tier 3，同层不互相引用，经 Contracts 的接口与消息主题协作。右：平台库实体与共库租户的业务数据在主库，独立库租户的业务数据在各自的库，从库只分担平台库的只读读取" :min-width="760">
    <div class="xd-row gd-lp">
      <div class="xd-group">
        <div class="xd-group-title">模块怎么分</div>
        <div class="xd-col">
          <div class="xd-row">
            <div class="xd-node is-brand"><strong>业务包 A</strong><small>Tier 3，一个团队</small></div>
            <div class="xd-node is-brand"><strong>业务包 B</strong><small>Tier 3，一个团队</small></div>
            <div class="xd-node is-muted"><strong>可选模块</strong><small>按开关装配</small></div>
          </div>
          <div class="xd-node is-danger"><strong>同层不引用</strong><small>A 不能引用 B，TierDependencyTests 拦下</small></div>
          <div class="xd-arrow is-down" />
          <div class="xd-node is-green"><strong>Contracts</strong><small>跨包接口、消息主题；实现方登记，消费方按可能没有实现来写</small></div>
          <div class="xd-node"><strong>Tier 0–2</strong><small>身份、租户、组织、权限与平台能力</small></div>
        </div>
      </div>
      <div class="xd-group">
        <div class="xd-group-title">数据放在哪</div>
        <div class="xd-col">
          <div class="xd-node is-brand"><strong>主库（平台库）</strong><small>平台库实体：租户目录、套餐、菜单、存储配置…；共库租户的租户库实体也在这里，按 tenant_id 过滤</small></div>
          <div class="xd-row">
            <div class="xd-node"><strong>共库租户</strong><small>Field：与主库同库，无 shard 连接</small></div>
            <div class="xd-node is-purple"><strong>独立库租户</strong><small>Database：只建租户库实体的表，连接串加密存在租户目录</small></div>
          </div>
          <div class="xd-node is-muted"><strong>从库（可选）</strong><small>只给平台库；只读工作单元读从库，授权相关的读钉在主库</small></div>
          <div class="xd-node is-warn"><strong>跨库写入</strong><small>顺序提交，不是两阶段提交；要原子的写放在同一个库</small></div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.gd-lp > .xd-group {
  flex: 1 1 0;
}
</style>
