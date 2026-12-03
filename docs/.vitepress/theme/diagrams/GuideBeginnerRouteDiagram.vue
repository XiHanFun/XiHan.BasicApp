<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="新手路线：每一步做完先对照「应看到」，对不上再看「卡住先查」，不要带着问题进下一步" :min-width="640">
    <div class="xd-layer">
      <div class="xd-layer-label">准备依赖<small>工具与数据库</small></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>应看到</strong><small>dotnet、node、pnpm 版本达标；PostgreSQL 接受连接</small></div>
        <div class="xd-node is-warn"><strong>卡住先查</strong><small>5432 端口被占、postgres 账号的密码不是 postgres</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">启动后端<small>建库、建表、写种子</small></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>应看到</strong><small>日志出现 Startup seeding completed.，/scalar 能打开</small></div>
        <div class="xd-node is-warn"><strong>卡住先查</strong><small>RUNTIME_VALIDATION_001、连不上 Redis、数据库认证失败</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">启动前端<small>开发服务器 9100</small></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>应看到</strong><small>http://localhost:9100 出现登录页</small></div>
        <div class="xd-node is-warn"><strong>卡住先查</strong><small>接口 404 / 502：后端没起来或代理目标不对</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">登录<small>平台侧与租户侧</small></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>应看到</strong><small>superadmin 进工作台；demo 的 admin 进租户侧</small></div>
        <div class="xd-node is-warn"><strong>卡住先查</strong><small>种子还没跑完、验证码、首次登录要求改密</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">加一个功能<small>仓库的增删改查</small></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>应看到</strong><small>构建 0 警告、门禁全过；租户侧出现「仓库管理」</small></div>
        <div class="xd-node is-warn"><strong>卡住先查</strong><small>文案键不齐、没重新生成契约、套餐没放行新权限码</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">往下读<small>按需深入</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>后端</strong><small>开发流程、权限、多租户</small></div>
        <div class="xd-node is-brand"><strong>前端</strong><small>开发流程、Schema 驱动页面</small></div>
        <div class="xd-node is-brand"><strong>部署</strong><small>容器一体部署、单机部署</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
