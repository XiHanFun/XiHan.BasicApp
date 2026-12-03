<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="令牌的来去：登录换到一对令牌，之后访问令牌过期就用刷新令牌轮换；切换租户与二次验证都在同一个会话里换发令牌，注销或吊销后只能重新登录" :min-width="720">
    <div class="xd-col">
      <div class="xd-row">
        <div class="xd-node"><strong>auth.login-config</strong><small>登录方式、是否要验证码</small></div>
        <div class="xd-arrow"></div>
        <div class="xd-node"><strong>auth.captcha</strong><small>开启图形验证码时先取</small></div>
        <div class="xd-arrow is-brand"></div>
        <div class="xd-node is-brand"><strong>auth.login</strong><small>密码登录；也可验证码、通行密钥、第三方登录</small></div>
        <div class="xd-arrow"></div>
        <div class="xd-node is-warn"><strong>auth.verify-two-factor</strong><small>返回 twoFactor 票据时的第二步</small></div>
      </div>
      <div class="xd-arrow is-down is-brand"></div>
      <div class="xd-row">
        <div class="xd-node is-green"><strong>令牌对</strong><small>访问令牌（JWT，缺省 120 分钟）与刷新令牌（缺省 7 天），绑定一个会话 sid</small></div>
        <div class="xd-arrow is-brand"></div>
        <div class="xd-group sat-after">
          <div class="xd-group-title">同一个会话里</div>
          <div class="xd-row">
            <div class="xd-node is-brand"><strong>auth.refresh</strong><small>401 时轮换，旧刷新令牌即失效</small></div>
            <div class="xd-node is-brand"><strong>auth.switch-tenant</strong><small>换租户，sid 不变</small></div>
            <div class="xd-node is-brand"><strong>auth.step-up</strong><small>二次验证后换发</small></div>
            <div class="xd-node is-danger"><strong>auth.logout</strong><small>会话吊销，回登录</small></div>
          </div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.sat-after {
  flex: 3 1 0;
  min-width: 0;
}

strong {
  overflow-wrap: anywhere;
}
</style>
