export type DisplayMode =
  | 'Single'
  | 'Windowed'
  | 'Fullscreen'
  | 'AllMonitors'
  | 'SelectedMonitors'
  | 'Span'

export type ResolutionMode = 'Dynamic' | 'Fixed'

export type ConnectionType = 'Rdp' | 'Ssh'

export type SshAuthenticationType = 'Password' | 'PrivateKey' | 'Certificate' | 'Ppk'

export interface ConnectionDisplaySettings {
  displayMode: DisplayMode
  selectedMonitorIds: number[]
  resolutionMode: ResolutionMode
  width: number
  height: number
  enableClipboard: boolean
  enableAudio: boolean
  enableDriveRedirection: boolean
  enableSmartSizing: boolean
  enableFullscreenFloatbar: boolean
  ignoreCertificateWarning: boolean
  customArguments?: string | null
}

export interface Connection {
  id: string
  type: ConnectionType
  name: string
  host: string
  port: number
  domain?: string | null
  username: string
  credentialKey?: string | null
  sshAuthenticationType: SshAuthenticationType
  sshPrivateKeyPath?: string | null
  sshCertificatePath?: string | null
  groupId?: string | null
  groupName?: string | null
  tags: string[]
  notes?: string | null
  isFavorite: boolean
  createdAt: string
  updatedAt: string
  displaySettings: ConnectionDisplaySettings
}

export interface UpsertConnectionRequest {
  type: ConnectionType
  name: string
  host: string
  port: number
  domain?: string | null
  username: string
  sshAuthenticationType: SshAuthenticationType
  sshPrivateKeyPath?: string | null
  sshCertificatePath?: string | null
  groupId?: string | null
  tags: string[]
  notes?: string | null
  password?: string
  savePassword: boolean
  isFavorite: boolean
  displaySettings: ConnectionDisplaySettings
}

export interface Group {
  id: string
  name: string
  parentGroupId?: string | null
  createdAt: string
  updatedAt: string
}

export interface AppSettings {
  freeRdpBinaryName: string
  customBinaryPath?: string | null
  openBrowserOnStart: boolean
  frontendUrl: string
  platform: string
  binaryStatus: BinaryResolutionResult
}

export interface HealthResponse {
  status: string
  utc: string
}

export interface RuntimeInfo {
  apiBaseUrl: string
  platform: string
  rdpClient: string
}

export interface BinaryResolutionResult {
  requestedBinary: string
  executablePath?: string | null
  isFound: boolean
  installHint: string
  checkedPaths: string[]
}

export interface MonitorInfo {
  id: number
  name: string
  width?: number | null
  height?: number | null
  x?: number | null
  y?: number | null
  isPrimary?: boolean | null
}

export interface MonitorDetectionResult {
  monitors: MonitorInfo[]
  rawOutput: string
  parsed: boolean
  errorMessage?: string | null
}

export interface LaunchResult {
  historyId: string
  processId?: number | null
  startedAt: string
  status: string
  commandPreview: string
  errorMessage?: string | null
}

export interface SshLaunchResult {
  startedAt: string
  status: string
  commandPreview: string
  errorMessage?: string | null
}

export interface PortTestResult {
  host: string
  port: number
  isOpen: boolean
  elapsed: string
  errorMessage?: string | null
}

export interface HistoryItem {
  id: string
  connectionId: string
  connectionName?: string | null
  startedAt: string
  endedAt?: string | null
  processId?: number | null
  status: string
  exitCode?: number | null
  errorMessage?: string | null
  commandPreview: string
}
