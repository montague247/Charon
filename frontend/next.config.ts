import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import type { NextConfig } from "next";

interface VersionConfig {
  version?: string;
}

function readJsonVersion(filePath: string): string | undefined {
  if (!fs.existsSync(filePath)) {
    return undefined;
  }
  try {
    const parsed = JSON.parse(fs.readFileSync(filePath, "utf8")) as VersionConfig;
    const value = parsed.version?.trim();
    return value ? value : undefined;
  } catch {
    return undefined;
  }
}

function runGit(args: string[], cwd: string): string | undefined {
  try {
    const output = execFileSync("git", args, {
      cwd,
      encoding: "utf8",
      stdio: ["ignore", "pipe", "ignore"],
    }).trim();
    return output || undefined;
  } catch {
    return undefined;
  }
}

function resolveVersionInfo() {
  const cwd = process.cwd();
  const frontendDir = fs.existsSync(path.join(cwd, "frontend", "package.json"))
    ? path.join(cwd, "frontend")
    : cwd;
  const repoRoot = path.resolve(frontendDir, "..");

  const projectVersionPath = path.join(frontendDir, "version.json");
  const globalVersionPath = path.join(repoRoot, "version.json");
  const packageJsonPath = path.join(frontendDir, "package.json");

  let versionSourceFile: string | undefined;
  let version = readJsonVersion(projectVersionPath);
  if (version) {
    versionSourceFile = projectVersionPath;
  } else {
    version = readJsonVersion(globalVersionPath);
    if (version) {
      versionSourceFile = globalVersionPath;
    } else {
      version = readJsonVersion(packageJsonPath) ?? "0.0.0";
    }
  }

  const coreVersion = version.split("+")[0];

  const envSha = process.env.GITHUB_SHA?.trim();
  const commitSha =
    (envSha ? envSha.slice(0, 10) : undefined) ??
    runGit(["rev-parse", "--short=10", "HEAD"], frontendDir) ??
    "";

  let buildNumber = process.env.GITHUB_RUN_NUMBER?.trim();
  if (!buildNumber) {
    if (versionSourceFile) {
      const baseCommit = runGit(
        ["log", "-n", "1", "--format=%H", "--", versionSourceFile],
        repoRoot,
      );
      if (baseCommit) {
        buildNumber = runGit(["rev-list", "--count", `${baseCommit}..HEAD`], repoRoot);
      }
    }
    buildNumber ??= runGit(["rev-list", "--count", "HEAD"], frontendDir) ?? "0";
  }

  const metadataParts = [`build.${buildNumber}`];
  if (commitSha) {
    metadataParts.push(commitSha);
  }
  const informationalVersion = `${coreVersion}+${metadataParts.join(".")}`;

  return {
    version: coreVersion,
    buildNumber,
    commitSha,
    informationalVersion,
  };
}

const versionInfo = resolveVersionInfo();

const nextConfig: NextConfig = {
  env: {
    NEXT_PUBLIC_APP_VERSION: versionInfo.version,
    NEXT_PUBLIC_APP_BUILD_NUMBER: versionInfo.buildNumber,
    NEXT_PUBLIC_APP_COMMIT_SHA: versionInfo.commitSha,
    NEXT_PUBLIC_APP_INFORMATIONAL_VERSION: versionInfo.informationalVersion,
  },
};

export default nextConfig;
