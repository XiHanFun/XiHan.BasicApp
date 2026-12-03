<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="密码登录的关卡：先核对凭据，开了双因素即停在挑战、由第二步接着走；开会话这一段各种登录方式共用，任何一关不过都不签发令牌" :min-width="720">
    <div class="xd-group">
      <div class="xd-group-title">核对凭据（auth.login）</div>
      <div class="xd-row">
        <div class="xd-node"><strong>登录节流</strong><small>账号 + 地址、地址跨账号只数失败</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>图形验证码</strong><small>开着才查，一次性</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>租户可进入</strong><small>存在、启用、没到期</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>账号状态</strong><small>停用、锁定、失败锁定期</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-brand"><strong>核对密码</strong><small>同一账号排队，错了计数</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-row">
      <div class="xd-node is-warn">
        <strong>开了双因素</strong>
        <small>只给票据与可用方式，不开会话；<code>auth.verify-two-factor</code> 凭票据与码进入下一段</small>
      </div>
      <div class="xd-node is-muted">
        <strong>没开双因素</strong>
        <small>直接进入下一段</small>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-group">
      <div class="xd-group-title">开会话（各种登录方式共用）</div>
      <div class="xd-row">
        <div class="xd-node"><strong>登录守卫</strong><small>登录时机的访问策略、外部主体状态</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>写会话</strong><small>要先改密或开双因素的即锁定；发登录提醒</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>登录策略</strong><small>挤掉超出设备数的旧会话</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>激活会话角色</strong><small>按动态职责分离挑角色</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-green"><strong>签发令牌对</strong><small>令牌只带激活的角色</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
