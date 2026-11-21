# Regras para o otimizador (R8) da versão final.

# youtubedl-android: lê respostas JSON do yt-dlp com Jackson, que acha classes e campos pelo nome
# (reflexão). Se o R8 renomear/remover, o app quebra ao iniciar o download
# ("ExceptionInInitializerError ... is not a concrete class").
-keep class com.yausername.** { *; }
-keep class com.fasterxml.jackson.** { *; }
-keepattributes Signature, *Annotation*, EnclosingMethod, InnerClasses

# Commons Compress (usado para descompactar o Python na primeira execução): registra os tipos de
# campo extra do ZIP por reflexão ("class ... is not a concrete class" se o R8 mexer).
-keep class org.apache.commons.compress.** { *; }
-dontwarn org.apache.commons.compress.**
-keep class org.apache.commons.io.** { *; }
-dontwarn org.apache.commons.io.**
-dontwarn com.fasterxml.jackson.databind.**
-dontwarn java.beans.**
-dontwarn org.w3c.dom.bootstrap.DOMImplementationRegistry
