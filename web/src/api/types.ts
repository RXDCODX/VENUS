export type ProviderConfig = { providerKey: string; priority: number; enabled: boolean }

export type Config = {
  id: string
  name: string
  enabled: boolean
  archivedAt?: string | null
  telegramChatId: string
  telegramChatTitle?: string | null
  telegramChatUsername?: string | null
  cronExpression: string
  timeZoneId: string
  tagsQuery: string
  allowedRatings: string[]
  unknownRatingPolicy: string
  providerStrategy: string
  postsPerTick: number
  maxQueueSize: number
  searchPageCursor: number
  lastSearchAt?: string | null
  lastPublishAt?: string | null
  lastErrorCode?: string | null
  lastErrorMessage?: string | null
  createdAt: string
  updatedAt: string
  providers: ProviderConfig[]
  queueCount: number
}

export type Publication = {
  id: string
  configId: string
  candidateId: string
  status: string
  scheduledAt?: string | null
  publishedAt?: string | null
  telegramMessageId?: string | null
  attemptCount: number
  nextAttemptAt?: string | null
  lastErrorCode?: string | null
  lastErrorMessage?: string | null
  providerKey: string
  externalPostId: string
  previewUrl?: string | null
  fileUrl?: string | null
  rating?: string | null
  sourceUrl?: string | null
  createdAt: string
}

export type DashboardStats = {
  activeConfigs: number
  queuedPublications: number
  publishedLast24h: number
  failedLast24h: number
  deliveryUnknown: number
  lastPublishAt?: string | null
  componentHealth: Record<string, string>
}

export type UserInfo = { userId: string; userName: string; roles: string[] }
export type ChannelCheck = { ok: boolean; chatId?: string; title?: string; username?: string; type?: string; canPost: boolean; error?: string }
export type SearchTestResult = { providerKey: string; externalPostId: string; previewUrl?: string; fileUrl?: string; rating?: string; tags: string[] }
export type SearchTestResponse = { ok: boolean; results: SearchTestResult[]; error?: string; usedProvider?: string }
