<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";

const packageFiles = [
  { name: "InventoryFeature.cs", note: "[assembly: AppPackage]、清单、Configure 登记全部内容", brand: true },
  { name: "InventoryCapabilities.cs", note: "能力 ID basicapp.inventory 与版本" },
  { name: "InventoryPermissions.cs", note: "权限码与描述（作用侧、是否审计）" },
  { name: "InventoryPages.cs", note: "菜单页面：路由、标题键、图标、读权限" },
  { name: "InventoryMessages.cs", note: "消息目录名、消息键常量" },
  { name: "InventoryErrors.cs", note: "错误码 INVENTORY_<KIND>_<NNN>" },
  { name: "InventoryJsonContext.cs", note: "请求与响应的源生成序列化" },
  { name: "Domain/Entities/", note: "实体：表名、列名、索引显式写出" },
  { name: "Operations/<资源>/", note: "操作与请求响应 record" },
  { name: "Queries/", note: "分页、投影与联表查询" },
  { name: "Localization/", note: "10 个区域的 JSON 文案（嵌入资源）" },
];

const hostPoints = [
  { group: "解决方案", items: ["backend/XiHan.BasicApp.slnx", "backend/XiHanFun.Local.slnx"] },
  { group: "宿主工程", items: ["XiHan.BasicApp.Host.csproj：ProjectReference", "BasicAppHost.cs：按开关 UseFeature", "HostModules.cs：开关属性与读取", "appsettings.json 与 ConfigurationSchema.json：开关配置", "BasicAppOpenApi.cs：接口文档分组"] },
  { group: "前端", items: ["src/modules/inventory/setup.ts", "src/modules/inventory/locales/（10 个区域）", "src/modules/inventory/views/<页面>/index.vue"] },
  { group: "测试", items: ["Integration.Tests/InventoryTests.cs"] },
];
</script>

<template>
  <DiagramFrame caption="新增能力包要动的地方：左边是包自己的目录与文件，按需再加 Handlers、Middleware、Jobs、Infrastructure、Seeds、Schema 目录；右边是包外要登记的位置，漏掉任何一处，构建、架构测试或集成测试会指出来" :min-width="680">
    <div class="xd-grid apm-grid">
      <div class="xd-group">
        <div class="xd-group-title">backend/src/XiHan.BasicApp.Inventory/</div>
        <div class="xd-col apm-list">
          <div v-for="file in packageFiles" :key="file.name" class="xd-node apm-item" :class="{ 'is-brand': file.brand }">
            <strong>{{ file.name }}</strong><small>{{ file.note }}</small>
          </div>
        </div>
      </div>
      <div class="xd-arrow is-brand apm-arrow" />
      <div class="xd-col">
        <div v-for="point in hostPoints" :key="point.group" class="xd-group">
          <div class="xd-group-title">{{ point.group }}</div>
          <div class="xd-col apm-list">
            <div v-for="item in point.items" :key="item" class="xd-node apm-item" :class="{ 'is-green': point.group === '前端', 'is-purple': point.group === '测试' }">
              <span>{{ item }}</span>
            </div>
          </div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.apm-grid {
  grid-template-columns: 1fr 28px 1fr;
  align-items: center;
}

.apm-list {
  gap: 6px;
}

.apm-item {
  flex: 0 0 auto;
  padding: 4px 10px;
}

.apm-item strong {
  font-family: var(--vp-font-family-mono);
  font-size: 12px;
}

.apm-item span {
  font-family: var(--vp-font-family-mono);
  font-size: 12px;
}

.apm-arrow {
  justify-self: center;
}
</style>
