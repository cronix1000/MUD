<script setup lang="ts">
definePageMeta({ layout: false })
useHead({ title: 'Sign in — MudAdmin' })

const route = useRoute()
const auth = useAuth()

const username = ref('')
const password = ref('')
const token = ref('')
const confirmPassword = ref('')
const email = ref('')
const error = ref<string | null>(null)
const busy = ref(false)

const setupMode = computed(() => !auth.user.value && auth.needsSetup.value)

async function submit() {
  if (busy.value) return
  error.value = null
  if (setupMode.value && password.value !== confirmPassword.value) {
    error.value = 'The two passwords do not match.'
    return
  }
  busy.value = true
  try {
    if (setupMode.value) {
      await auth.setup({ token: token.value.trim(), username: username.value.trim(), password: password.value, email: email.value.trim() })
    } else {
      await auth.login(username.value.trim(), password.value)
    }
    password.value = ''
    await navigateTo(safeRedirectPath(route.query.redirect), { replace: true })
  } catch (e: unknown) {
    const err = e as { data?: { statusMessage?: string }; message?: string }
    error.value = err.data?.statusMessage ?? err.message ?? 'Could not sign in.'
    password.value = ''
  } finally {
    busy.value = false
  }
}

function clearForm() {
  username.value = ''
  password.value = ''
  token.value = ''
  confirmPassword.value = ''
  email.value = ''
  error.value = null
}
</script>

<template>
  <div class="desktop logon-desktop">
    <form class="win dialog" @submit.prevent="submit">
      <div class="win-title">
        <UiIcon :name="setupMode ? 'lock' : 'key'" :size="16" />
        <span>MudAdmin</span>
      </div>
      <div class="dialog-body flex-col gap-2">
        <div class="flex gap-3 items-start mb-1">
          <UiIcon :name="setupMode ? 'lock' : 'key'" :size="32" class="shrink-0" />
          <p>
            <template v-if="setupMode">No administrator exists yet. Create the first account with the admin token used for the server console.</template>
            <template v-else>Type your user name and password to open the world-building tools.</template>
          </p>
        </div>

        <p v-if="auth.tableMissing.value" class="notice notice-warn">
          Administrator accounts are not set up yet. Run the database migrations once (npm run db:migrate), then reload this page.
        </p>
        <p v-if="setupMode && auth.setupBlocked.value" class="notice notice-error">{{ auth.setupBlocked.value }}</p>

        <div class="grid grid-cols-[124px_1fr] gap-x-3 gap-y-2 items-center">
          <template v-if="setupMode">
            <label for="logon-token">Admin token</label>
            <input id="logon-token" v-model="token" type="password" autocomplete="off" spellcheck="false" :disabled="busy" />
          </template>
          <label for="logon-username">User name</label>
          <input id="logon-username" v-model="username" autocomplete="username" spellcheck="false" :disabled="busy" />
          <label for="logon-password">Password</label>
          <input id="logon-password" v-model="password" type="password" autocomplete="current-password" :disabled="busy" />
          <template v-if="setupMode">
            <label for="logon-confirm">Confirm password</label>
            <input id="logon-confirm" v-model="confirmPassword" type="password" autocomplete="new-password" :disabled="busy" />
            <label for="logon-email">Email (optional)</label>
            <input id="logon-email" v-model="email" type="email" autocomplete="email" spellcheck="false" :disabled="busy" />
          </template>
        </div>

        <p v-if="error" class="notice notice-error">{{ error }}</p>
      </div>
      <div class="dialog-actions">
        <button type="button" :disabled="busy" @click="clearForm">Clear</button>
        <button type="submit" class="btn-primary" :disabled="busy || auth.tableMissing.value">
          {{ busy ? 'One moment…' : (setupMode ? 'Create' : 'OK') }}
        </button>
      </div>
    </form>
    <p class="logon-caption">MudAdmin — world-building tools</p>
  </div>
</template>

<style scoped>
.logon-desktop {
  position: relative;
  display: flex;
  flex-direction: column;
}
.logon-caption {
  position: absolute;
  left: 14px;
  bottom: 12px;
  margin: 0;
  color: #ffffff;
  text-shadow: 1px 1px 0 #000000;
}
</style>
