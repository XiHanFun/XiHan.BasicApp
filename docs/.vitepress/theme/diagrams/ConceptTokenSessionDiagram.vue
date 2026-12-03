<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="本应用的登录令牌：短期的 JWT 访问令牌负责无状态校验，库里的会话行负责吊销；每次调用都按令牌里的 sid 再核对一次会话，结果在共享缓存里存一小段时间" :min-width="600">
    <div class="xd-group">
      <div class="xd-group-title">登录（auth.login 等）签发一对令牌</div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>访问令牌</strong><small>JWT，HS256 签名，缺省 120 分钟</small><small><code>sub</code> <code>sid</code> <code>tenant</code> <code>role</code> <code>auth_time</code></small></div>
        <div class="xd-node is-green"><strong>刷新令牌</strong><small>32 字节随机串，缺省 7 天</small><small>库里只存 SHA-256 散列，每次刷新都换新</small></div>
        <div class="xd-node"><strong>会话行 <code>sys_user_session</code></strong><small>用户、当前租户、到期与吊销时间、设备与登录地点</small><small>签发时的账号安全戳</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-group">
      <div class="xd-group-title">之后每次调用</div>
      <div class="xd-row">
        <div class="xd-node cts-header"><strong>请求头</strong><small><code>Authorization: Bearer …</code></small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>验证 JWT</strong><small>签名、签发者、受众、过期</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-warn"><strong>会话门禁</strong><small>按 <code>sid</code> 核对会话未吊销、未过期、安全戳未变</small><small>结果缓存 30 秒</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-brand"><strong>操作</strong><small>授权、租户、数据范围</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-row">
      <div class="xd-node is-green"><strong>访问令牌到期</strong><small><code>auth.refresh</code> 用刷新令牌换新的一对，会话有效期顺延</small></div>
      <div class="xd-node is-danger"><strong>注销、强制下线、改密</strong><small>吊销会话或换新安全戳，已签出的访问令牌随之被拒</small></div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.cts-header {
  flex-grow: 1.15;
}
</style>
