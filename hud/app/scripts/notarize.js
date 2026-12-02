// @ts-check
const { notarize } = require("@electron/notarize");

/**
 * electron-builder afterSign hook — notarizes the signed .app bundle.
 *
 * Required environment variables:
 *   APPLE_ID                    — Apple ID email
 *   APPLE_APP_SPECIFIC_PASSWORD — App-specific password (appleid.apple.com)
 *   APPLE_TEAM_ID               — Team ID (UD5572DA49)
 *
 * Skip notarization by setting SKIP_NOTARIZE=true (useful for local dev builds).
 */
exports.default = async function notarizing(context) {
  const { electronPlatformName, appOutDir } = context;

  if (electronPlatformName !== "darwin") {
    console.log("[notarize] Skipping — not macOS.");
    return;
  }

  if (process.env.SKIP_NOTARIZE === "true") {
    console.log("[notarize] Skipping — SKIP_NOTARIZE=true.");
    return;
  }

  const appleId = process.env.APPLE_ID;
  const appleIdPassword = process.env.APPLE_APP_SPECIFIC_PASSWORD;
  const teamId = process.env.APPLE_TEAM_ID;

  if (!appleId || !appleIdPassword || !teamId) {
    console.warn(
      "[notarize] Skipping — missing APPLE_ID, APPLE_APP_SPECIFIC_PASSWORD, or APPLE_TEAM_ID.",
    );
    return;
  }

  const appName = context.packager.appInfo.productFilename;
  const appPath = `${appOutDir}/${appName}.app`;

  console.log(`[notarize] Notarizing ${appPath}…`);

  await notarize({
    appPath,
    appleId,
    appleIdPassword,
    teamId,
    tool: "notarytool",
  });

  console.log("[notarize] Done.");
};
