<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="部署形态取舍：先看要不要多个实例，单机再按有没有 Docker、是什么系统选；四种形态用同一份发布产物与同一套配置键，换形态不换程序" :min-width="640">
    <div class="xd-node is-brand dsm-question">
      <strong>需要多个后端实例吗？</strong>
      <small>高可用、滚动升级不停服、单台机器扛不住负载</small>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-grid dsm-split">
      <div class="xd-group">
        <div class="xd-group-title">否：单机，一个后端进程</div>
        <div class="xd-row">
          <div class="xd-node is-green">
            <strong>Docker Compose</strong>
            <small>服务器能用 Docker 时首选</small>
            <span class="xd-tag">一条命令起全套</span>
            <span class="xd-tag">init 自动建表与种子</span>
            <span class="xd-tag">换镜像即升级</span>
          </div>
          <div class="xd-node">
            <strong>Linux 原生</strong>
            <small>不用容器的 Linux 服务器</small>
            <span class="xd-tag">systemd 托管</span>
            <span class="xd-tag">Nginx 托管前端</span>
            <span class="xd-tag">中间件自备</span>
          </div>
          <div class="xd-node">
            <strong>Windows</strong>
            <small>只能用 Windows Server 时</small>
            <span class="xd-tag">IIS 进程内托管</span>
            <span class="xd-tag">应用池要常驻</span>
            <span class="xd-tag">不能注册成服务</span>
          </div>
        </div>
      </div>
      <div class="xd-group">
        <div class="xd-group-title">是：多实例</div>
        <div class="xd-node is-purple">
          <strong>多实例集群</strong>
          <small>在单机形态之上加：</small>
          <span class="xd-tag">Redis</span>
          <span class="xd-tag">RabbitMQ 或 Redis Streams</span>
          <span class="xd-tag">共享密钥与文件</span>
          <span class="xd-tag">负载均衡</span>
        </div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-node is-muted dsm-common">
      <strong>各形态都要</strong>
      <small>关系库（缺省 PostgreSQL）、两把至少 32 字节的密钥、持久的数据目录、HTTPS 反向代理、首次初始化（建表与种子）</small>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.dsm-question,
.dsm-common {
  text-align: center;
}

.dsm-split {
  grid-template-columns: 3fr 1.1fr;
  align-items: stretch;
}

.dsm-split .xd-group {
  display: flex;
  flex-direction: column;
}

.dsm-split .xd-group > .xd-node,
.dsm-split .xd-row {
  flex: 1 1 auto;
}
</style>
