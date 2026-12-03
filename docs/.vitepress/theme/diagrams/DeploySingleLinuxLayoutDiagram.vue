<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="Linux 原生部署的目录与进程：程序目录只读、配置与密钥在 /etc、可写数据集中在 /var/lib，systemd 以专用账号运行宿主，日志进 journald" :min-width="640">
    <div class="xd-layer">
      <div class="xd-layer-label">入口<small>root 管理</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand">
          <strong>Nginx</strong>
          <small>443 / 80；前端 <code>/var/www/xihan-basicapp</code></small>
        </div>
        <div class="xd-arrow is-brand" />
        <div class="xd-node is-brand">
          <strong>xihan-basicapp.service</strong>
          <small>systemd 单元，<code>User=basicapp</code>，监听 <code>127.0.0.1:9710</code></small>
        </div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">读<small>服务账号只读</small></div>
      <div class="xd-row">
        <div class="xd-node">
          <strong><code>/opt/xihan-basicapp</code></strong>
          <small>发布产物：程序、<code>appsettings.json</code>、<code>Schema/</code>、<code>IpDatabases/</code>；<code>WorkingDirectory</code> 指向这里</small>
        </div>
        <div class="xd-node is-warn">
          <strong><code>/etc/xihan-basicapp/basicapp.env</code></strong>
          <small>连接串与密钥；<code>root:basicapp</code>，权限 640</small>
        </div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">写<small>服务账号独占</small></div>
      <div class="xd-row">
        <div class="xd-node is-green">
          <strong><code>/var/lib/xihan-basicapp</code></strong>
          <small><code>files/</code> 文件 · <code>keys/</code> 数据保护密钥 · <code>blobs/</code> · <code>plugins/</code>；要备份</small>
        </div>
        <div class="xd-node is-muted">
          <strong>journald</strong>
          <small>标准输出与错误，<code>journalctl -u xihan-basicapp</code></small>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>
