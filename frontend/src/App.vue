<script setup lang="ts">
import { computed } from 'vue'
import { useRoute } from 'vue-router'
import { storeToRefs } from 'pinia'
import { ConfirmDialog, ToastContainer } from '@trainpaths/nb-ui'
import AppNav from './components/AppNav.vue'
import CodeDialog from './components/two-factor/CodeDialog.vue'
import { useAuthStore } from './stores/auth'

const route = useRoute()
const { user } = storeToRefs(useAuthStore())
// signed-in app views only; editor + preview are full-screen; temporary password: nothing to navigate to yet
const showNav = computed(() => !!route.meta.requiresAuth && !route.meta.hideNav && !user.value?.mustChangePassword)
</script>

<template>
	<AppNav v-if="showNav" />
	<!-- md+: room for the fixed sidebar -->
	<div :class="{ 'md:pl-220': showNav }">
		<router-view />
	</div>
	<!-- bottom right, ~70% down: clear of the editor header + bottom-edge controls -->
	<ToastContainer position="right-16 bottom-[25vh]" />
	<ConfirmDialog />
	<CodeDialog />
</template>
