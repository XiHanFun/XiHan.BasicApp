<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="从单实例扩到多实例：本来就在库里的不用动，其余按行挪到共享的地方；左列是单实例缺省的位置，右列是多实例要放的位置" :min-width="600">
    <div class="xd-grid dcls-grid">
      <div class="dcls-head">状态</div>
      <div class="dcls-head">单实例（缺省）</div>
      <div />
      <div class="dcls-head">多实例</div>

      <div class="dcls-label">缓存、分布式锁、限流计数</div>
      <div class="xd-node is-muted">进程内</div>
      <div class="xd-arrow is-brand" />
      <div class="xd-node is-purple"><strong>Redis</strong><small>两级缓存：本机一份，失效经 Redis 通知各实例</small></div>

      <div class="dcls-label">会话门禁、验证码、两步验证与第三方登录的中间状态</div>
      <div class="xd-node is-muted">进程内缓存</div>
      <div class="xd-arrow is-brand" />
      <div class="xd-node is-purple"><strong>Redis</strong><small>哪个实例收到下一步都认得</small></div>

      <div class="dcls-label">实时推送与在线状态</div>
      <div class="xd-node is-muted">本进程的连接</div>
      <div class="xd-arrow is-brand" />
      <div class="xd-node is-purple"><strong>Redis 背板 + 共享缓存</strong><small>/hubs 另要会话粘滞</small></div>

      <div class="dcls-label">领域事件与广播</div>
      <div class="xd-node is-muted">进程内代理</div>
      <div class="xd-arrow is-brand" />
      <div class="xd-node is-brand"><strong>RabbitMQ 或 Redis Streams</strong><small>二选一</small></div>

      <div class="dcls-label">上传的文件、签名地址的文件</div>
      <div class="xd-node is-muted">本机目录 /app/data</div>
      <div class="xd-arrow is-brand" />
      <div class="xd-node is-brand"><strong>共享卷或 S3 兼容服务</strong></div>

      <div class="dcls-label">数据保护密钥</div>
      <div class="xd-node is-muted">本机目录 /app/data/keys</div>
      <div class="xd-arrow is-brand" />
      <div class="xd-node is-brand"><strong>共享目录</strong><small>各实例读写同一个密钥环</small></div>

      <div class="dcls-label">会话、作业选主与领取、工作流租约、升级锁</div>
      <div class="xd-node is-green">数据库</div>
      <div class="xd-arrow" />
      <div class="xd-node is-green"><strong>数据库</strong><small>不用动</small></div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.dcls-grid {
  grid-template-columns: minmax(150px, 1.2fr) minmax(120px, 1fr) 40px minmax(180px, 1.4fr);
  align-items: center;
}

.dcls-head {
  font-size: 12px;
  font-weight: 600;
  color: var(--vp-c-text-2);
}

.dcls-label {
  font-size: 13px;
  color: var(--vp-c-text-1);
}
</style>
