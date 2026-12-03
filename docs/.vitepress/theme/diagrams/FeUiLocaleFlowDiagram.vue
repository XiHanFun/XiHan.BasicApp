<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="语言与时区从前端到后端的传递：区域随每个请求以 Accept-Language 上行，后端按它取消息目录；时间一律以 UTC 往返，显示时按用户的应用时区换算，业务日由服务端的业务时区切" :min-width="640">
    <div class="xd-layer">
      <div class="xd-layer-label">语言 · 前端<small>~/locales、~/request</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>偏好：区域</strong><small>已存的 → 浏览器语言 → <code>en-US</code></small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>setLocale</strong><small>懒加载壳层与各模块文案，切 vue-i18n 与组件库语言包，写 <code>&lt;html lang&gt;</code></small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>请求层</strong><small>每个请求带 <code>Accept-Language</code></small></div>
      </div>
    </div>
    <div class="xd-arrow is-down is-brand" />
    <div class="xd-layer">
      <div class="xd-layer-label">语言 · 后端<small>框架的本地化</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>区域协商</strong><small>按权重对照 <code>XiHan:<wbr>Localization:<wbr>Locales</code>，协商不到用 <code>DefaultLocale</code></small></div>
        <div class="xd-arrow" />
        <div class="xd-node"><strong>消息目录</strong><small>各包 <code>Localization/&lt;区域&gt;.json</code>、附加语言包、数据库译文</small></div>
        <div class="xd-arrow" />
        <div class="xd-node is-green"><strong>本地化输出</strong><small>错误的 <code>detail</code>、权限显示名、OpenAPI 说明</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">时间 · 后端<small>只存 UTC</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>存储与返回</strong><small>带 <code>Z</code> 的 ISO 8601，不按请求换算时区</small></div>
        <div class="xd-node is-muted"><strong>业务时区</strong><small>系统参数 <code>settings.business-time-zone</code>：日报、按日限额在服务端切天</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">时间 · 前端<small>~/utils</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>formatDate</strong><small>按偏好的应用时区显示（缺省 <code>Asia/Shanghai</code>，留空跟随浏览器）</small></div>
        <div class="xd-node"><strong>按天统计的请求</strong><small>带时区名 <code>timeZone</code>，或该时区的 UTC 偏移分钟</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
