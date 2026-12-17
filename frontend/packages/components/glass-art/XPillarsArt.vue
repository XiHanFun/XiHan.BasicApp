<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import darkIntro from './assets/pillars-dark-intro.avif'
import darkStill from './assets/pillars-dark-still.avif'
import darkLoop from './assets/pillars-dark.avif'
import lightIntro from './assets/pillars-light-intro.avif'
import lightStill from './assets/pillars-light-still.avif'
import lightLoop from './assets/pillars-light.avif'
import XGlassArt from './XGlassArt.vue'

/**
 * XiHan.UI 的玻璃动图：十六根水晶柱沿对角线一波一波从空中落下，拼成一片；整体边转边组装，拼好后一直匀速旋转
 */
defineOptions({ name: 'XPillarsArt' })

const dark = { intro: darkIntro, loop: darkLoop, still: darkStill }
const light = { intro: lightIntro, loop: lightLoop, still: lightStill }
</script>

<template>
  <XGlassArt :dark="dark" :light="light" />
</template>
