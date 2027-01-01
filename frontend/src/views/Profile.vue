<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'
import { Tabs } from '@trainpaths/nb-ui'
import { useI18n } from 'vue-i18n'
import { useAuthStore } from '../stores/auth'
import { useInstanceStore } from '../stores/instance'
import ProfileDetails from '../components/ProfileDetails.vue'
import TwoFactorCard from '../components/two-factor/TwoFactorCard.vue'
import BackupsPanel from '../components/backups/BackupsPanel.vue'
import UsersPanel from '../components/users/UsersPanel.vue'

const route = useRoute()
const router = useRouter()
const { user, authType } = storeToRefs(useAuthStore())
const instance = useInstanceStore()

// the API enforces both too; this only hides the tabs
const isSuperAdmin = computed(() => authType.value === 'staff' && !!user.value?.roles?.includes('super_admin'))
const seesUsers = computed(() => isSuperAdmin.value || instance.config.publicAuth)
const { t } = useI18n()
const tabs = computed(() => [
	{ key: 'profile', label: t('screens.profile.title') },
	...(seesUsers.value ? [{ key: 'users', label: t('admin.users.tab') }] : []),
	...(isSuperAdmin.value ? [{ key: 'backups', label: t('admin.backups.tab') }] : []),
])
const loggedOut = () => router.push({ name: 'admin-login' })
// in the query so a reload or link lands on the same tab
const tab = computed({
	get: () => tabs.value.find((item) => item.key === route.query.tab)?.key ?? 'profile',
	set: (key: string) => router.replace({ query: { ...route.query, tab: key === 'profile' ? undefined : key } }),
})
</script>

<template>
	<div
		class="mx-auto p-32 font-sans"
		:class="tabs.length > 1 ? 'max-w-800' : 'max-w-600'"
	>
		<h1 class="mb-24 text-2xl font-bold">{{ $t('screens.profile.title') }}</h1>
		<Tabs
			v-if="tabs.length > 1"
			v-model="tab"
			:tabs="tabs"
			data-testid="profile-tabs"
		>
			<template #profile>
				<ProfileDetails
					password-to="/admin/change-password"
					@logged-out="loggedOut"
				/>
				<TwoFactorCard />
			</template>
			<template #users>
				<UsersPanel
					v-if="tab === 'users'"
					:super-admin="isSuperAdmin"
				/>
			</template>
			<template #backups>
				<BackupsPanel v-if="tab === 'backups'" />
			</template>
		</Tabs>
		<template v-else>
			<ProfileDetails
				password-to="/admin/change-password"
				@logged-out="loggedOut"
			/>
			<TwoFactorCard />
		</template>
	</div>
</template>
