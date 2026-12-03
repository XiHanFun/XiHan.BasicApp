<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="仓库分区：后端能力包是业务实现，宿主导出契约；前端从契约生成接口层，页面按后端页面登记放进对应模块" :min-width="640">
    <div class="xd-col">
      <div class="xd-row">
        <div class="xd-group srm-part">
          <div class="xd-group-title">backend/</div>
          <div class="xd-col">
            <div class="xd-node is-brand"><strong>src/XiHan.BasicApp.&lt;包&gt;</strong><small>能力包，Tier 0–3：实体、操作、权限、页面、种子、文案</small></div>
            <div class="xd-node is-brand"><strong>src/XiHan.BasicApp.Host</strong><small>装配、普通端点、命令、配置、表结构脚本</small></div>
            <div class="xd-node"><strong>test/</strong><small>架构测试、集成测试</small></div>
            <div class="xd-node is-muted"><strong>samples/CrmPlugin</strong><small>进程外插件示例</small></div>
          </div>
        </div>
        <div class="srm-links">
          <div class="srm-link"><span>contracts export</span><div class="xd-arrow is-brand"></div></div>
          <div class="srm-link"><span>页面登记下发</span><div class="xd-arrow"></div></div>
        </div>
        <div class="xd-group srm-part">
          <div class="xd-group-title">frontend/</div>
          <div class="xd-col">
            <div class="xd-node is-green"><strong>contracts/</strong><small>导出的 openapi.json 等，入库</small></div>
            <div class="xd-node is-brand"><strong>packages/（别名 ~）</strong><small>生成的契约层、请求、壳层、公共组件</small></div>
            <div class="xd-node is-brand"><strong>src/modules/&lt;包&gt;（别名 @）</strong><small>与能力包对应的页面、文案、setup.ts</small></div>
            <div class="xd-node"><strong>scripts/ · e2e/</strong><small>契约生成与门禁；端到端冒烟</small></div>
          </div>
        </div>
      </div>
      <div class="xd-group">
        <div class="xd-group-title">仓库根</div>
        <div class="xd-row">
          <div class="xd-node is-muted"><strong>docs/</strong><small>本文档站</small></div>
          <div class="xd-node is-muted"><strong>plans/</strong><small>总体方案与对齐矩阵</small></div>
          <div class="xd-node is-muted"><strong>.agents/skills/</strong><small>仓库技能</small></div>
          <div class="xd-node is-muted"><strong>.github/</strong><small>CI、发布镜像、部署文档</small></div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.srm-part {
  flex: 1 1 0;
  min-width: 0;
}

.srm-links {
  display: flex;
  flex: 0 0 104px;
  flex-direction: column;
  justify-content: space-around;
}

.srm-link {
  display: flex;
  flex-direction: column;
  gap: 4px;
  color: var(--vp-c-text-2);
  font-size: 12px;
  text-align: center;
}

.srm-link .xd-arrow {
  flex: none;
  width: 100%;
}
</style>
