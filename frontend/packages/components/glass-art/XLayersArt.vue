<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import darkIntro from './assets/layers-dark-intro.avif'
import darkStill from './assets/layers-dark-still.avif'
import darkLoop from './assets/layers-dark.avif'
import lightIntro from './assets/layers-light-intro.avif'
import lightStill from './assets/layers-light-still.avif'
import lightLoop from './assets/layers-light.avif'
import XGlassArt from './XGlassArt.vue'

/**
 * XiHan.Framework 的玻璃动图：底板从下面升起，中间板与排满小方块的顶层依次从上方落下叠好；整体边转边组装，拼好后一直匀速旋转
 */
defineOptions({ name: 'XLayersArt' })

const dark = { intro: darkIntro, loop: darkLoop, still: darkStill }
const light = { intro: lightIntro, loop: lightLoop, still: lightStill }
</script>

<template>
  <XGlassArt :dark="dark" :light="light" />
</template>
