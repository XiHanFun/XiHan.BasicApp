<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import darkIntro from './assets/panels-dark-intro.avif'
import darkStill from './assets/panels-dark-still.avif'
import darkLoop from './assets/panels-dark.avif'
import lightIntro from './assets/panels-light-intro.avif'
import lightStill from './assets/panels-light-still.avif'
import lightLoop from './assets/panels-light.avif'
import XGlassArt from './XGlassArt.vue'

/**
 * 设计器的玻璃动图：两层玻璃圆盘从下面升起，四片弧形立板从上方依次落下围住它；整体边转边组装，拼好后一直匀速旋转
 */
defineOptions({ name: 'XPanelsArt' })

const dark = { intro: darkIntro, loop: darkLoop, still: darkStill }
const light = { intro: lightIntro, loop: lightLoop, still: lightStill }
</script>

<template>
  <XGlassArt :dark="dark" :light="light" />
</template>
