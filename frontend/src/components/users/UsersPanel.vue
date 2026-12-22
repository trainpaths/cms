<script setup lang="ts">
import { useInstanceStore } from '../../stores/instance'
import CustomerList from './CustomerList.vue'
import StaffList from './StaffList.vue'

/**
 * Profile → Users: admins (super admins only) and, on sites with customer accounts (`publicAuth`), customer logins
 * (every admin). The API enforces the same.
 */
defineProps<{ superAdmin: boolean }>()
const instance = useInstanceStore()
</script>

<template>
	<div class="flex flex-col gap-16">
		<StaffList v-if="superAdmin" />
		<CustomerList
			v-if="instance.config.publicAuth"
			:can-delete="superAdmin"
		/>
	</div>
</template>
