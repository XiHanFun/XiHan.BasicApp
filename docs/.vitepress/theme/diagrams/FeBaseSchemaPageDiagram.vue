<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="页面只写一份 PageSchema：SchemaPage 从字段定义派生搜索、列、导出与导入，所有取数与写入都经资源适配器换成 ~/contracts 的操作调用" :min-width="720">
    <div class="xd-row fe-sp">
      <div class="xd-group">
        <div class="xd-group-title">页面写的 PageSchema</div>
        <div class="xd-col">
          <div class="xd-node is-brand"><strong>fields</strong><small>ListFieldSchema[]，字段单一事实源</small></div>
          <div class="xd-node"><strong>actions</strong><small>scope：page / row / batch</small></div>
          <div class="xd-node"><strong>权限码</strong><small>export / import / remove / statusPermission</small></div>
          <div class="xd-node is-brand"><strong>resource</strong><small>资源适配器</small></div>
        </div>
      </div>
      <div class="xd-arrow" />
      <div class="xd-group">
        <div class="xd-group-title">SchemaPage 派生出的</div>
        <div class="xd-col">
          <div class="xd-node"><strong>搜索区</strong><small>常用、高级、日期区间、多选</small></div>
          <div class="xd-node"><strong>表格</strong><small>列设置、多列排序、树表、行速览</small></div>
          <div class="xd-node"><strong>操作</strong><small>工具栏、行菜单、批量浮条</small></div>
          <div class="xd-node"><strong>导出与导入</strong><small>本地 CSV、导出中心、导入对话框</small></div>
          <div class="xd-node is-muted"><strong>个人设置</strong><small>按 pageCode 存，可跨设备同步</small></div>
        </div>
      </div>
      <div class="xd-arrow" />
      <div class="xd-group">
        <div class="xd-group-title">资源适配器 → 契约</div>
        <div class="xd-col">
          <div class="xd-node"><strong>page / tree</strong><small>toPageRequest → 列表操作</small></div>
          <div class="xd-node"><strong>remove / updateStatus</strong><small>单条删除、启停，批量时逐条调</small></div>
          <div class="xd-node"><strong>create / importCenter</strong><small>前端逐行新建或服务端导入</small></div>
          <div class="xd-node"><strong>export</strong><small>exportCenter(列表操作 ID)</small></div>
          <div class="xd-node is-green"><strong>~/contracts</strong><small>生成的操作客户端</small></div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.fe-sp > .xd-group {
  flex: 1 1 0;
}
</style>
