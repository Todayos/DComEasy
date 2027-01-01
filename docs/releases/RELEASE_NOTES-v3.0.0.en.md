# DComEasy v3.0.0

## What's changed

- English is the default interface language. You can switch to Simplified Chinese in the sidebar.
- Configuration templates now use UTF-8 JSON and keep the `.dc` extension. Exports omit the OPC password by default.

## Migrating encrypted templates from 2.x

DComEasy 3.0 cannot import encrypted `.dc` files. Keep the original file until you have verified the new template.

1. On the source PC, open **Configuration** in DComEasy 3.0. Enter the OPC username and select the same authentication level, protocols, DCOM permissions and repairs as before.
2. Open **Templates** and select **Export**. Save the new template under a different name. Leave **Include OPC password in this export** unchecked to keep the password out of the plaintext file.
3. On the target PC, open **Configuration → Templates → Import** and select the new file. Review **Changes** before applying anything. Importing only loads a draft.

See the [template guide](../usage.en.md#import-and-export-json-configuration-templates) for the settings that transfer between PCs.
