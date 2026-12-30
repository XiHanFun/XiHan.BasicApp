<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一项外观偏好怎样落到页面上：store 里的值由两个组合函数写到 html 根元素，令牌桥把 XiHan.UI 的 --xh-* 改写到应用令牌上，组件库与应用样式只读语义令牌，于是一起换" :min-width="620">
    <div class="xd-layer">
      <div class="xd-layer-label">偏好<small>Pinia 的 app store</small></div>
      <div class="xd-row">
        <div class="xd-node is-brand"><strong>theme / layout / preferences 三片</strong><small>每项经 bindPersist 落 localStorage（键前缀 <code>xihan_</code>），按开关经 user-settings 跨端同步</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">写到根元素<small>&lt;html&gt;</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>useTheme</strong><small><code>--primary</code> 与 <code>--xh-color-brand-*</code> 色阶、Material You 色调、<code>--radius</code> / <code>--radius-card</code></small></div>
        <div class="xd-node"><strong>useHtmlStyle</strong><small><code>.dark</code> / <code>.light</code>、<code>data-theme</code>、<code>data-density</code>、<code>data-font-weight</code>、<code>data-contrast</code>、<code>data-xh-chart-palette</code>、根字号、灰度与色弱滤镜</small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">令牌<small>packages/design</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>variables.css</strong><small>应用令牌（HSL 分量），亮暗两套，首帧缺省值</small></div>
        <div class="xd-node is-green"><strong>xihan-ui.css 令牌桥</strong><small><code>xihan.overrides</code> 层：<code>--xh-*</code> ← 应用令牌，<code>--xh-radius-seed</code> ← <code>--radius</code></small></div>
      </div>
    </div>
    <div class="xd-arrow is-down" />
    <div class="xd-layer">
      <div class="xd-layer-label">消费方<small>只读语义令牌</small></div>
      <div class="xd-row">
        <div class="xd-node"><strong>XiHan.UI 组件</strong><small>含经 Portal 挂出的浮层壳</small></div>
        <div class="xd-node"><strong>应用样式</strong><small>packages/design、页面 &lt;style&gt;</small></div>
        <div class="xd-node"><strong>Tailwind 工具类</strong><small><code>@theme inline</code> 在使用处解析</small></div>
      </div>
    </div>
  </DiagramFrame>
</template>
