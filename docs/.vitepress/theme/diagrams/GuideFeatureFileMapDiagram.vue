<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="「仓库」功能动到的文件：新包里的文件全是新建的，解决方案与宿主共改四处登记；契约由后端导出、前端生成，最后补一个前端模块" :min-width="720">
    <div class="xd-layer">
      <div class="xd-layer-label">后端新包<small>src/<wbr>XiHan.<wbr>BasicApp.<wbr>Inventory</small></div>
      <div class="xd-grid gd-ff-grid">
        <div class="xd-node"><strong>工程</strong><small>XiHan.<wbr>BasicApp.<wbr>Inventory.<wbr>csproj</small></div>
        <div class="xd-node"><strong>实体</strong><small>Domain/<wbr>Entities/<wbr>Warehouse.cs</small></div>
        <div class="xd-node"><strong>操作与契约</strong><small>Operations/<wbr>Warehouses/<wbr>*.cs</small></div>
        <div class="xd-node"><strong>列表查询</strong><small>Queries/<wbr>WarehouseQueries.cs</small></div>
        <div class="xd-node"><strong>权限码、页面</strong><small>InventoryPermissions.cs、InventoryPages.cs</small></div>
        <div class="xd-node"><strong>错误码、消息键</strong><small>InventoryErrors.cs、InventoryMessages.cs</small></div>
        <div class="xd-node"><strong>后端文案</strong><small>Localization/&lt;区域&gt;.json × 10</small></div>
        <div class="xd-node is-brand"><strong>装配</strong><small>InventoryFeature.cs，另有 Capabilities、JsonContext</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">登记<small>改已有文件</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>解决方案</strong><small>XiHan.<wbr>BasicApp.<wbr>slnx（联调源码时另加 XiHanFun.<wbr>Local.<wbr>slnx）</small></div>
        <div class="xd-node"><strong>工程引用</strong><small>Host/<wbr>XiHan.<wbr>BasicApp.<wbr>Host.<wbr>csproj</small></div>
        <div class="xd-node is-brand"><strong>UseFeature</strong><small>Host/<wbr>BasicAppHost.cs</small></div>
        <div class="xd-node"><strong>接口文档分组</strong><small>Host/<wbr>BasicAppOpenApi.cs</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">契约<small>命令产出，不手改</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>contracts export</strong><small>frontend/contracts/*.json</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-green"><strong>pnpm gen:contracts</strong><small>frontend/packages/contracts/*</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">前端模块<small>src/<wbr>modules/<wbr>inventory</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>启动钩子</strong><small>setup.ts</small></div>
        <div class="xd-node"><strong>前端文案</strong><small>locales/&lt;区域&gt;.ts × 10</small></div>
        <div class="xd-node"><strong>资源与表单</strong><small>views/<wbr>warehouses/<wbr>use-warehouses.ts</small></div>
        <div class="xd-node is-brand"><strong>页面</strong><small>views/<wbr>warehouses/<wbr>index.vue</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.gd-ff-grid {
  grid-template-columns: repeat(3, minmax(0, 1fr));
}
</style>
