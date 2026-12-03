<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="访问策略与权限条件在一次外部调用里的位置：访问策略在认人之后、授权之前按层求值，登录时再由登录守卫带上账号的角色求一次；权限条件排在框架授权之后，只判定操作声明的那个权限码" :min-width="720">
    <div class="xd-layer">
      <div class="xd-layer-label">Tenant 阶段<small>访问策略中间件</small></div>
      <div class="xd-row">
        <div class="xd-node is-danger"><strong>登录失败封禁</strong><small>来源地址封禁中即 503；策略总开关关了也照常</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-warn"><strong>平台层</strong><small>全部外部调用；拦下即不看租户层</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-warn"><strong>租户层</strong><small>已登录的本租户调用</small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>限流</strong><small>没被拦下的再按命中的限流策略计数，超出即 429</small></div>
      </div>
    </div>
    <div class="xd-group">
      <div class="xd-group-title">一层之内</div>
      <div class="xd-row">
        <div class="xd-node"><strong>按优先级、再按编码</strong><small>只看启用且此刻有效的策略</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-green"><strong>有放行命中</strong><small>这一层不拒绝</small></div>
        <div class="xd-node is-danger"><strong>否则第一条命中的拒绝</strong><small>403 <code>ACCESS_DENIED_004</code></small></div>
        <div class="xd-node is-muted"><strong>只记录</strong><small>只写命中记录</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">登录时<small>登录守卫</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>核对凭据</strong><small>密码、验证码、通行密钥、第三方</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-warn"><strong>平台层与目标租户层</strong><small>带上账号此刻的角色再求一次</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-green"><strong>签发令牌</strong><small>拦下即 <code>ACCESS_DENIED_005</code>，不签发</small></div>
      </div>
    </div>
    <div class="xd-layer">
      <div class="xd-layer-label">Authorize 阶段<small>权限条件</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>框架授权</strong><small>乐观：有条件的授予算持有，有条件的拒绝不拿走</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-purple"><strong>权限条件中间件</strong><small>按来源、主体与时刻精确判定操作声明的权限码</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-danger"><strong>不满足</strong><small><code>Enforce</code> 即 403 <code>ACCESS_DENIED_003</code>；<code>LogOnly</code> 只记录</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
