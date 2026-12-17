<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import darkIntro from './assets/cube-dark-intro.avif'
import darkStill from './assets/cube-dark-still.avif'
import darkLoop from './assets/cube-dark.avif'
import lightIntro from './assets/cube-light-intro.avif'
import lightStill from './assets/cube-light-still.avif'
import lightLoop from './assets/cube-light.avif'
import XGlassArt from './XGlassArt.vue'

/**
 * XiHan.BasicApp 的玻璃动图：八块玻璃方块从上方依次落下（先底层、再上层），拼成一个中间发蓝光的大立方；整体边转边组装，拼好后一直匀速旋转
 */
defineOptions({ name: 'XCubeArt' })

const dark = { intro: darkIntro, loop: darkLoop, still: darkStill }
const light = { intro: lightIntro, loop: lightLoop, still: lightStill }
</script>

<template>
  <XGlassArt :dark="dark" :light="light" />
</template>
