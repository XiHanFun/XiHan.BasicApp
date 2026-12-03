<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="工程文件只声明要哪个框架包，引用方式由打开或构建的解决方案决定：BasicApp 解决方案走 NuGet 包，Local 解决方案走同级框架源码" :min-width="560">
    <div class="xd-col">
      <div class="xd-node is-brand">
        <strong>工程文件</strong>
        <small><code>&lt;XiHanFrameworkReference Include="XiHan.Framework.Xxx" /&gt;</code>，不写路径与版本</small>
      </div>
      <div class="xd-arrow is-down" />
      <div class="xd-node">
        <strong>Directory.Build.targets</strong>
        <small>按 <code>UseXiHanFrameworkSource</code> 翻译成 PackageReference 或 ProjectReference</small>
      </div>
      <div class="xd-arrow is-down" />
      <div class="xd-grid sfr-grid">
        <div class="xd-group">
          <div class="xd-group-title">backend/XiHan.BasicApp.slnx</div>
          <div class="xd-node is-green">
            <strong>NuGet 包</strong>
            <small>版本取 <code>XiHanFrameworkPackageVersion</code>；日常开发、CI 与镜像都走这条，克隆即可构建</small>
          </div>
        </div>
        <div class="xd-group">
          <div class="xd-group-title">backend/XiHanFun.Local.slnx</div>
          <div class="xd-node is-purple">
            <strong>同级框架源码</strong>
            <small><code>../XiHan.Framework/framework/src</code>，检出锁定在 <code>XiHanFrameworkCommit</code>，<code>FrameworkPinTests</code> 核对</small>
          </div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.sfr-grid {
  grid-template-columns: 1fr 1fr;
}
</style>
