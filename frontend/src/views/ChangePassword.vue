<script setup lang="ts">
import { computed } from 'vue'
import { useRouter } from 'vue-router'
import ChangePasswordForm from '../components/ChangePasswordForm.vue'
import { STAFF_PASSWORD_MIN } from '../lib/password'
import { useAuthStore } from '../stores/auth'

const router = useRouter()
const authStore = useAuthStore()
const required = computed(() => !!authStore.user?.mustChangePassword)

async function logout() {
	await authStore.logout()
	router.push({ name: 'admin-login' })
}
</script>

<template>
	<div class="mx-auto max-w-480 p-32 font-sans">
		<ChangePasswordForm
			back-to="/admin/profile"
			:min-length="STAFF_PASSWORD_MIN"
			:required="required"
			@logout="logout"
			@changed="router.push({ name: 'admin-login' })"
		/>
	</div>
</template>
